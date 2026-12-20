using System.Text.RegularExpressions;

namespace TaiLauncher.Core;

public sealed class ServerStore
{
    private static readonly Regex HostPattern = new(@"^[A-Za-z0-9._:\-]+$", RegexOptions.Compiled);
    private readonly LauncherPaths _paths;

    public ServerStore(LauncherPaths paths) => _paths = paths;

    public IReadOnlyList<ServerInfo> List(string instanceId)
    {
        try
        {
            var stored = JsonFile.TryRead<List<ServerInfo>>(_paths.InstanceServers(instanceId)) ?? [];

            return stored
                .Where(server => server is not null &&
                                !string.IsNullOrWhiteSpace(server.Id) &&
                                !string.IsNullOrWhiteSpace(server.Host) &&
                                server.Port is >= 1 and <= 65535 &&
                                HostPattern.IsMatch(server.Host)).ToList();
        }
        catch (IOException)
        {
            return [];

        }
        catch (UnauthorizedAccessException)
        {
            return [];
        }
    }

    public ServerInfo? Add(string instanceId, string? name, string? host, string? portText, out string error)
    {
        error = "";
        host = host?.Trim() ?? "";

        if (host.StartsWith('[') && host.EndsWith(']'))
            host = host[1..^1];

        if (host.Length is 0 or > 253 || !HostPattern.IsMatch(host))
        {
            error = "Enter a server address like play.example.com or 192.168.1.20.";
            return null;
        }

        var port = 25565;
        var portTrimmed = portText?.Trim() ?? "";

        if (portTrimmed.Length > 0 && (!int.TryParse(portTrimmed, out port) || port < 1 || port > 65535))
        {
            error = "Port must be a number from 1 to 65535.";
            return null;
        }

        var list = List(instanceId).ToList();

        if (list.Any(server => string.Equals(server.Host, host, StringComparison.OrdinalIgnoreCase) && server.Port == port))
        {
            error = "That server is already in the list.";
            return null;
        }

        var cleanName = name?.Trim() ?? "";
        if (cleanName.Length == 0)
            cleanName = host;
        else if (cleanName.Length > 40)
            cleanName = cleanName[..40];

        var server = new ServerInfo { Name = cleanName, Host = host, Port = port };
        list.Add(server);
        Save(instanceId, list);
        return server;
    }

    public bool Remove(string instanceId, string serverId)
    {
        var list = List(instanceId).ToList();
        var removed = list.RemoveAll(server => server.Id == serverId);

        if (removed == 0)
            return false;

        Save(instanceId, list);
        return true;
    }

    private void Save(string instanceId, List<ServerInfo> servers)
    {
        var path = _paths.InstanceServers(instanceId);
        var temp = path + ".tmp";

        Directory.CreateDirectory(_paths.InstanceDir(instanceId));
        JsonFile.Write(temp, servers);
        File.Move(temp, path, overwrite: true);
    }
}