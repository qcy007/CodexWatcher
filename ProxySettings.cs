using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using Microsoft.Win32;

internal sealed class ProxySettings
{
    internal int Port;
    internal string Executable;

    internal static ProxySettings Load(string home)
    {
        var settings = new ProxySettings { Executable = Path.Combine(home, "EasyProxy.exe") };
        string path = Path.Combine(home, "CodexWatcher.ini");
        if (!File.Exists(path)) return settings;
        foreach (var line in File.ReadAllLines(path)) {
            string text = line.Trim();
            if (text.Length == 0 || text.StartsWith("#") || text.StartsWith(";")) continue;
            var pair = text.Split(new[] { '=' }, 2);
            if (pair.Length != 2) throw new InvalidDataException("Expected key=value in CodexWatcher.ini.");
            string value = pair[1].Trim();
            switch (pair[0].Trim().ToLowerInvariant()) {
                case "port":
                    if (value.Equals("auto", StringComparison.OrdinalIgnoreCase)) settings.Port = 0;
                    else if (!int.TryParse(value, out settings.Port) || settings.Port < 1 || settings.Port > 65535)
                        throw new InvalidDataException("Port must be auto or 1-65535 in CodexWatcher.ini.");
                    break;
                case "easyproxypath":
                    if (value.Length == 0) break;
                    if (!Regex.IsMatch(value, @"^[A-Za-z]:\\") ||
                        !string.Equals(Path.GetFileName(value), "EasyProxy.exe", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("EasyProxyPath must be a full local path to EasyProxy.exe.");
                    settings.Executable = Path.GetFullPath(value);
                    break;
                default: throw new InvalidDataException("Unknown setting in CodexWatcher.ini.");
            }
        }
        return settings;
    }

    static IEnumerable<string> Sources()
    {
        yield return Environment.GetEnvironmentVariable("ALL_PROXY");
        const string key = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Internet Settings";
        if (object.Equals(Registry.GetValue(key, "ProxyEnable", 0), 1))
            yield return Registry.GetValue(key, "ProxyServer", "") as string;
        yield return Environment.GetEnvironmentVariable("HTTPS_PROXY");
        yield return Environment.GetEnvironmentVariable("HTTP_PROXY");
        yield return "127.0.0.1:10808;127.0.0.1:7890;127.0.0.1:7891;127.0.0.1:7897";
    }

    internal int Resolve()
    {
        return Select(Sources(), AcceptsUdp);
    }

    internal int Select(IEnumerable<string> sources, Func<int, bool> accepts)
    {
        if (Port != 0) return accepts(Port) ? Port : 0;
        var seen = new HashSet<int>();
        foreach (string source in sources) {
            if (string.IsNullOrEmpty(source)) continue;
            foreach (string entry in source.Split(';')) {
                var match = Regex.Match(entry.Trim(),
                    @"^(?:(?:socks5?|https?)=)?(?:(?:socks5?h?|https?)://)?(?:127\.0\.0\.1|localhost):([0-9]{1,5})/?$",
                    RegexOptions.IgnoreCase);
                if (!match.Success) continue;
                int port = int.Parse(match.Groups[1].Value);
                if (port > 0 && port <= 65535 && seen.Add(port) && accepts(port)) return port;
            }
        }
        return 0;
    }

    // Local RFC 1928 negotiation only. Closing TCP releases the association.
    internal static bool AcceptsUdp(int port)
    {
        try {
            using (var client = new TcpClient(AddressFamily.InterNetwork)) {
                var connect = client.BeginConnect(IPAddress.Loopback, port, null, null);
                using (var wait = connect.AsyncWaitHandle)
                    if (!wait.WaitOne(350)) return false;
                client.EndConnect(connect);
                client.ReceiveTimeout = client.SendTimeout = 500;
                using (var stream = client.GetStream())
                using (var read = new BinaryReader(stream)) {
                    stream.Write(new byte[] { 5, 1, 0 }, 0, 3);
                    if (read.ReadByte() != 5 || read.ReadByte() != 0) return false;
                    stream.Write(new byte[] { 5, 3, 0, 1, 0, 0, 0, 0, 0, 0 }, 0, 10);
                    if (read.ReadByte() != 5 || read.ReadByte() != 0 || read.ReadByte() != 0) return false;
                    int type = read.ReadByte();
                    int size = type == 1 ? 4 : type == 4 ? 16 : type == 3 ? read.ReadByte() : 0;
                    if (size == 0 || read.ReadBytes(size).Length != size) return false;
                    return read.ReadUInt16() != 0;
                }
            }
        } catch (SocketException) { return false; }
          catch (IOException) { return false; }
    }
}
