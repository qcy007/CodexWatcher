using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Principal;
using System.Threading;
class TestNode {
    static void Serve() {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        File.WriteAllText("port", ((IPEndPoint)listener.LocalEndpoint).Port.ToString());
        while (true) {
            using (var client = listener.AcceptTcpClient())
            using (var stream = client.GetStream())
            using (var reader = new BinaryReader(stream)) {
                if (BitConverter.ToString(reader.ReadBytes(3)) != "05-01-00") continue;
                stream.Write(new byte[]{5,0},0,2);
                if (BitConverter.ToString(reader.ReadBytes(10)) != "05-03-00-01-00-00-00-00-00-00") continue;
                stream.Write(new byte[]{5,0,0,1,127,0,0,1,8,0},0,10);
            }
        }
    }
    static int Main(string[] args) {
        string name=Process.GetCurrentProcess().ProcessName;
        string key=@"Local\WatcherTest." + name;
        if(name=="FakeProxy") {
            string proxy="socks5://127.0.0.1:"+File.ReadAllText("port");
            if (string.Join(" ",args)!="skydive start --proxy "+proxy+" --tray" ||
                Environment.GetEnvironmentVariable("ALL_PROXY")!=proxy ||
                Environment.GetEnvironmentVariable("HTTP_PROXY")!=proxy ||
                Environment.GetEnvironmentVariable("HTTPS_PROXY")!=proxy) return 8;
            key=@"Local\WatcherTest.Proxy."+WindowsIdentity.GetCurrent().User.Value;
            if (File.Exists("cancel")) return 9;
        }
        using (var ev = new EventWaitHandle(false,EventResetMode.ManualReset,key)) {
            if (name=="WatchTestApp") new Thread(Serve) { IsBackground=true }.Start();
            ev.WaitOne(120000);
            if(name=="FakeProxy") Thread.Sleep(250);
        }
        return 0;
    }
}
