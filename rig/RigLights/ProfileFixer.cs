using System.Text.Json;
using System.Text.Json.Nodes;

namespace RigLights;

/// <summary>Removes the per-zone override older profiles used to hide the reversed plug on the AORUS cover.</summary>
public static class ProfileFixer
{
    public static int FixFolder(string folder)
    {
        int changed = 0;
        foreach (string path in Directory.GetFiles(folder, "*.json"))
        {
            var root = JsonNode.Parse(File.ReadAllText(path));
            if (root is null || !Fix(root)) continue;
            File.WriteAllText(path, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            changed++;
        }
        return changed;
    }

    public static bool Fix(JsonNode root)
    {
        bool changed = false;
        foreach (var device in root["controllers"]?.AsArray() ?? [])
        {
            if (device?["name"]?.GetValue<string>().Contains("X570") != true) continue;
            foreach (var zone in device["zones"]?.AsArray() ?? [])
            {
                if (zone?["name"]?.GetValue<string>() != "I/O Cover" || zone["active_mode"]?.GetValue<int>() is null or -1) continue;
                zone["active_mode"] = -1;
                changed = true;
            }
        }
        return changed;
    }
}
