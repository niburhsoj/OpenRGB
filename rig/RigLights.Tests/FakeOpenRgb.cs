using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace RigLights.Tests;

/// <summary>Speaks enough of the OpenRGB protocol to stand in for the real thing.</summary>
sealed class FakeOpenRgb : IDisposable
{
    public sealed record Device(string Name, params (string Name, int Leds)[] Zones)
    {
        public string[] Modes { get; init; } = ["Direct", "Static"];
    }
    public sealed record Received(uint Id, int Device, byte[] Data)
    {
        public uint[] Colors => [.. Enumerable.Range(0, BitConverter.ToUInt16(Data, 4)).Select(i => BitConverter.ToUInt32(Data, 6 + i * 4))];
    }

    readonly TcpListener listener = new(IPAddress.Loopback, 0);
    readonly Device[] devices;
    TcpClient? client;
    public ConcurrentQueue<Received> Log { get; } = new();
    public int Connections;
    public volatile bool Frozen;                    // accepts data but never answers
    public byte[]? NextDescription;                 // sent once instead of the real one
    public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;

    public FakeOpenRgb(params Device[] devices)
    {
        this.devices = devices;
        listener.Start();
        _ = Task.Run(async () =>
        {
            while (true)
            {
                client = await listener.AcceptTcpClientAsync();
                Interlocked.Increment(ref Connections);
                try { await Serve(client.GetStream()); } catch (Exception e) when (e is IOException or ObjectDisposedException) { }
            }
        });
    }

    async Task Serve(NetworkStream s)
    {
        var header = new byte[16];
        while (true)
        {
            await s.ReadExactlyAsync(header);
            int device = BitConverter.ToInt32(header, 4);
            uint id = BitConverter.ToUInt32(header, 8);
            var data = new byte[BitConverter.ToInt32(header, 12)];
            await s.ReadExactlyAsync(data);
            Log.Enqueue(new(id, device, data));
            if (Frozen) continue;
            if (id == 40) await Send(s, id, 0, BitConverter.GetBytes(6));
            if (id == 0) await Send(s, id, 0, BitConverter.GetBytes(devices.Length));
            if (id == 1) { var d = NextDescription ?? Describe(devices[device]); NextDescription = null; await Send(s, id, device, d); }
        }
    }

    static async Task Send(NetworkStream s, uint id, int device, byte[] data)
    {
        using var m = new MemoryStream();
        m.Write("ORGB"u8); m.Write(BitConverter.GetBytes(device)); m.Write(BitConverter.GetBytes(id)); m.Write(BitConverter.GetBytes(data.Length)); m.Write(data);
        await s.WriteAsync(m.ToArray());
    }

    public Task DeviceListUpdated() => Send(client!.GetStream(), 100, 0, []);
    public void DropClient() => client!.Close();

    public static byte[] Describe(Device d)
    {
        using var m = new MemoryStream();
        using var w = new BinaryWriter(m);
        void Str(string v) { var b = Encoding.UTF8.GetBytes(v + "\0"); w.Write((ushort)b.Length); w.Write(b); }
        w.Write(0); w.Write(1);
        Str(d.Name); Str("vendor"); Str("description"); Str("1"); Str("serial"); Str("location");
        w.Write((ushort)d.Modes.Length); w.Write(0);
        foreach (var mode in d.Modes)
        {
            Str(mode);
            for (int i = 0; i < 12; i++) w.Write(i);
            w.Write((ushort)1); w.Write(0xff);
        }
        w.Write((ushort)d.Zones.Length);
        foreach (var z in d.Zones)
        {
            Str(z.Name); w.Write(1); w.Write(0); w.Write(z.Leds); w.Write(z.Leds);
            w.Write((ushort)12); w.Write(1); w.Write(1); w.Write(0);        // a 1x1 matrix map
            w.Write((ushort)1); Str("segment"); w.Write(1); w.Write(0); w.Write(z.Leds);
        }
        int leds = d.Zones.Sum(z => z.Leds);
        w.Write((ushort)leds);
        for (int i = 0; i < leds; i++) { Str("LED"); w.Write(i); }
        w.Write((ushort)leds);
        for (int i = 0; i < leds; i++) w.Write(0);
        return m.ToArray();
    }

    public void Dispose() { client?.Dispose(); listener.Stop(); }
}
