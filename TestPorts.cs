using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;

class TestPorts
{
    static void Check(bool ok, string title)
    {
        if (!ok) throw new Exception(title);
        Console.WriteLine("PASS " + title);
    }

    static bool Probe(byte[] greeting, byte[] reply)
    {
        var server = new TcpListener(IPAddress.Loopback, 0);
        server.Start();
        try {
            var task = Task.Run(() => {
                using (var client = server.AcceptTcpClient())
                using (var stream = client.GetStream())
                using (var reader = new BinaryReader(stream)) {
                    client.ReceiveTimeout = 2000;
                    reader.ReadBytes(3);
                    stream.Write(greeting, 0, greeting.Length);
                    if (reply == null) return;
                    reader.ReadBytes(10);
                    stream.Write(reply, 0, reply.Length);
                }
            });
            bool accepted = ProxySettings.AcceptsUdp(((IPEndPoint)server.LocalEndpoint).Port);
            if (!task.Wait(3000)) throw new TimeoutException();
            return accepted;
        } finally { server.Stop(); }
    }

    static int Main()
    {
        try {
            string home = AppDomain.CurrentDomain.BaseDirectory;
            string path = Path.Combine(home, "CodexWatcher.ini");
            var settings = ProxySettings.Load(home);
            Check(settings.Port == 0 && settings.Executable == Path.Combine(home, "EasyProxy.exe"), "default auto and portable path");
            var sources = new[] { "socks5://localhost:3333", "http=127.0.0.1:3333;socks=127.0.0.1:4444", "127.0.0.1:5555" };
            var tried = new List<int>();
            int chosen = settings.Select(sources, p => { tried.Add(p); return p != 3333; });
            Check(chosen == 4444 && tried.Count == 2, "auto fallback, deduplication and first success");
            Check(settings.Select(new[] { "http://example.org:1234", "localhost:65536", "127.0.0.1:0", "socks5://user@127.0.0.1:7777" }, p => true) == 0, "ignore invalid and nonlocal endpoints");
            File.WriteAllText(path, "Port=7897\nEasyProxyPath=C:\\Program Files\\EasyProxy\\EasyProxy.exe");
            settings = ProxySettings.Load(home);
            Check(settings.Executable == @"C:\Program Files\EasyProxy\EasyProxy.exe", "explicit EasyProxy path with spaces");
            Check(settings.Select(sources, p => true) == 7897, "manual wins");
            tried.Clear();
            Check(settings.Select(sources, p => { tried.Add(p); return p == 3333; }) == 0 && tried.Count == 1, "manual failure cannot switch proxy");
            File.WriteAllText(path, "# local config\nPort=auto\nEasyProxyPath=");
            Check(ProxySettings.Load(home).Port == 0, "restore auto");
            byte[] ok = { 5, 0 };
            Check(!Probe(new byte[] { 72, 84 }, null), "reject HTTP");
            Check(!Probe(new byte[] { 5, 2 }, null), "reject authentication required");
            Check(!Probe(ok, new byte[] { 5, 7, 0, 1, 0, 0, 0, 0, 0, 0 }), "reject UDP disabled");
            Check(!Probe(ok, new byte[] { 5, 0, 0, 1, 127 }), "reject truncated response");
            Check(Probe(ok, new byte[] { 5, 0, 0, 1, 127, 0, 0, 1, 55, 25 }), "accept UDP association");
            return 0;
        } catch (Exception ex) {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }
}
