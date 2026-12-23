using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text;

namespace RigLights;

public sealed record RgbZone(string Name, int LedStart, int LedCount);

/// <param name="Data">The mode exactly as the engine described it, to send back with small changes.</param>
public sealed record RgbMode(int Index, string Name, byte[] Data);

public sealed record RgbDevice(int Index, string Name, string Location, RgbZone[] Zones, int LedCount, RgbMode[] Modes);

/// <summary>Minimal OpenRGB SDK client (protocol 4). Not thread safe for reads: one owner pumps it.</summary>
public sealed class OpenRgbClient : IDisposable
{
    public const int Protocol = 4;
    const int HeaderSize = 16;
    const int MaxPacket = 32 * 1024 * 1024;

    enum Packet : uint
    {
        ControllerCount = 0, ControllerData = 1, ProtocolVersion = 40, SetClientName = 50,
        DeviceListUpdated = 100, UpdateLeds = 1050, SetCustomMode = 1100, UpdateMode = 1101,
    }

    /// <summary>How long the engine may take to answer or accept data before it counts as gone.</summary>
    public TimeSpan ReplyTimeout { get; init; } = TimeSpan.FromSeconds(10);

    readonly TcpClient tcp = new() { NoDelay = true };
    NetworkStream stream = null!;
    readonly byte[] header = new byte[HeaderSize];
    byte[] sendBuffer = new byte[4096];

    /// <summary>Set when the server said its device list changed; the owner clears it by re-reading.</summary>
    public bool DevicesChanged { get; private set; }

    public async Task ConnectAsync(string host, int port, CancellationToken ct)
    {
        await tcp.ConnectAsync(host, port, ct).AsTask().WaitAsync(ReplyTimeout, ct);
        stream = tcp.GetStream();
        await SendAsync(Packet.ProtocolVersion, 0, BitConverter.GetBytes(Protocol), ct);
        await ReceiveAsync(Packet.ProtocolVersion, ct);
        await SendAsync(Packet.SetClientName, 0, Encoding.UTF8.GetBytes("Rig Lights\0"), ct);
    }

    public async Task<RgbDevice[]> ReadDevicesAsync(CancellationToken ct)
    {
        DevicesChanged = false;
        int count = await CountDevicesAsync(ct);
        var devices = new RgbDevice[count];
        for (int i = 0; i < count; i++)
        {
            await SendAsync(Packet.ControllerData, i, BitConverter.GetBytes(Protocol), ct);
            devices[i] = ParseDevice(i, await ReceiveAsync(Packet.ControllerData, ct));
        }
        return devices;
    }

    /// <summary>Also proves that the engine still answers.</summary>
    public async Task<int> CountDevicesAsync(CancellationToken ct)
    {
        await SendAsync(Packet.ControllerCount, 0, ReadOnlyMemory<byte>.Empty, ct);
        int count = BinaryPrimitives.ReadInt32LittleEndian(await ReceiveAsync(Packet.ControllerCount, ct));
        return count is >= 0 and < 1000 ? count : throw new InvalidDataException($"Bad device count {count}");
    }

    /// <summary>Puts a device in its per-LED mode ("Direct" or "Custom").</summary>
    public Task SetCustomModeAsync(int device, CancellationToken ct) =>
        SendAsync(Packet.SetCustomMode, device, ReadOnlyMemory<byte>.Empty, ct);

    /// <summary>Starts one of the device's own effects. Leave colors out for effects that have none, or that use the LED colors.</summary>
    public Task UpdateModeAsync(int device, RgbMode mode, int speed, uint[]? colors, CancellationToken ct)
    {
        int fields = 2 + BinaryPrimitives.ReadUInt16LittleEndian(mode.Data);        // behind the name
        int colorsAt = fields + 12 * 4;
        byte[] body = colors is null ? [.. mode.Data] : [.. mode.Data[..colorsAt], .. BitConverter.GetBytes((ushort)colors.Length), .. colors.SelectMany(BitConverter.GetBytes)];
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(fields + 8 * 4), speed);
        byte[] packet = [.. BitConverter.GetBytes(8 + body.Length), .. BitConverter.GetBytes(mode.Index), .. body];
        return SendAsync(Packet.UpdateMode, device, packet, ct);
    }

    /// <summary>Sends every LED of a device. Colors are 0x00BBGGRR.</summary>
    public Task UpdateLedsAsync(int device, ReadOnlySpan<uint> colors, CancellationToken ct)
    {
        int size = 4 + 2 + colors.Length * 4;
        int total = HeaderSize + size;
        if (sendBuffer.Length < total) sendBuffer = new byte[total];
        var span = sendBuffer.AsSpan(0, total);
        WriteHeader(span, Packet.UpdateLeds, device, size);
        BinaryPrimitives.WriteInt32LittleEndian(span[16..], size);
        BinaryPrimitives.WriteUInt16LittleEndian(span[20..], (ushort)colors.Length);
        for (int i = 0; i < colors.Length; i++)
            BinaryPrimitives.WriteUInt32LittleEndian(span[(22 + i * 4)..], colors[i]);
        return WriteAsync(sendBuffer.AsMemory(0, total), ct);
    }

    /// <summary>Reads any waiting notifications and notices a closed connection. Never waits for new data.</summary>
    public async Task PumpAsync(CancellationToken ct)
    {
        while (stream.DataAvailable) await ReadPacketAsync(ct);
        if (tcp.Client.Poll(0, SelectMode.SelectRead) && tcp.Client.Available == 0)
            throw new IOException("OpenRGB closed the connection");
    }

    async Task<byte[]> ReceiveAsync(Packet wanted, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(ReplyTimeout);
        try
        {
            while (true)
            {
                var (id, data) = await ReadPacketAsync(timeout.Token);
                if (id == wanted) return data;
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new TimeoutException("OpenRGB does not answer"); }
    }

    async Task<(Packet, byte[])> ReadPacketAsync(CancellationToken ct)
    {
        await stream.ReadExactlyAsync(header, ct);
        if (!header.AsSpan(0, 4).SequenceEqual("ORGB"u8)) throw new InvalidDataException("Not an OpenRGB server");
        var id = (Packet)BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(8));
        int size = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(12));
        if (size is < 0 or > MaxPacket) throw new InvalidDataException($"Bad packet size {size}");
        var data = new byte[size];
        await stream.ReadExactlyAsync(data, ct);
        if (id == Packet.DeviceListUpdated) DevicesChanged = true;
        return (id, data);
    }

    async Task SendAsync(Packet id, int device, ReadOnlyMemory<byte> data, CancellationToken ct)
    {
        var packet = new byte[HeaderSize + data.Length];
        WriteHeader(packet, id, device, data.Length);
        data.CopyTo(packet.AsMemory(HeaderSize));
        await WriteAsync(packet, ct);
    }

    /// <summary>A frozen engine stops reading, and a plain write would then wait forever.</summary>
    Task WriteAsync(ReadOnlyMemory<byte> data, CancellationToken ct)
    {
        var write = stream.WriteAsync(data, ct);
        return write.IsCompletedSuccessfully ? Task.CompletedTask : write.AsTask().WaitAsync(ReplyTimeout, ct);
    }

    static void WriteHeader(Span<byte> target, Packet id, int device, int size)
    {
        "ORGB"u8.CopyTo(target);
        BinaryPrimitives.WriteInt32LittleEndian(target[4..], device);
        BinaryPrimitives.WriteUInt32LittleEndian(target[8..], (uint)id);
        BinaryPrimitives.WriteInt32LittleEndian(target[12..], size);
    }

    /// <summary>Parses a protocol 4 controller description.</summary>
    public static RgbDevice ParseDevice(int index, ReadOnlySpan<byte> data)
    {
        var r = new Reader(data);
        r.Skip(4);                      // total size
        r.Skip(4);                      // device type
        string name = r.String();
        r.String(); r.String(); r.String(); r.String();     // vendor, description, version, serial
        string location = r.String();
        var modes = new RgbMode[r.U16()];
        r.Skip(4);                      // active mode
        for (int i = 0; i < modes.Length; i++)
        {
            int from = data.Length - r.Left;
            string mode = r.String();
            r.Skip(12 * 4);             // value, flags, speed min/max, brightness min/max, colors min/max, speed, brightness, direction, color mode
            r.Skip(r.U16() * 4);
            modes[i] = new RgbMode(i, mode, data[from..(data.Length - r.Left)].ToArray());
        }
        var zones = new RgbZone[r.U16()];
        int start = 0;
        for (int i = 0; i < zones.Length; i++)
        {
            string zone = r.String();
            r.Skip(12);                 // type, min, max
            int count = r.I32();
            r.Skip(r.U16());            // matrix map
            int segments = r.U16();
            for (int s = 0; s < segments; s++) { r.String(); r.Skip(12); }
            zones[i] = new RgbZone(zone, start, count);
            start += count;
        }
        return new RgbDevice(index, name, location, zones, r.U16(), modes);
    }

    ref struct Reader(ReadOnlySpan<byte> data)
    {
        ReadOnlySpan<byte> rest = data;
        public readonly int Left => rest.Length;
        public void Skip(int n) => rest = rest[n..];
        public int U16() { int v = BinaryPrimitives.ReadUInt16LittleEndian(rest); Skip(2); return v; }
        public int I32() { int v = BinaryPrimitives.ReadInt32LittleEndian(rest); Skip(4); return v; }
        public string String()
        {
            int n = U16();
            var s = Encoding.UTF8.GetString(rest[..n]).TrimEnd('\0');
            Skip(n);
            return s;
        }
    }

    public void Dispose() => tcp.Dispose();
}
