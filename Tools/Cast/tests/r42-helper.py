"""Compile R42's unmodified discovery helper. No Unity, Wi-Fi or device claims."""
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile

root = Path(sys.argv[1]).resolve() if len(sys.argv)>1 else Path(__file__).resolve().parents[3]
with tempfile.TemporaryDirectory() as tmp:
    out = Path(tmp)
    major = int(subprocess.check_output(["dotnet","--version"]).split(b".")[0])
    (out/"Test.csproj").write_text(f"""<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net{major}.0</TargetFramework></PropertyGroup>
</Project>""")
    shutil.copyfile(root/"Assets/StemCast/CastLanDiscovery.cs", out/"CastLanDiscovery.cs")
    (out/"Program.cs").write_text("""using System;
using System.Net;
using static Stem.Cast.CastLanDiscovery;

int checkedCount = 0;
void Check(bool pass,string name) {
    if (!pass) throw new Exception(name);
    ++checkedCount;
}
IPAddress IP(string s) => IPAddress.Parse(s);
var gateway = IP("192.168.137.1");
var local = IP("192.168.137.42");
var mask = IP("255.255.255.0");
Check(gateway.Equals(AndroidGateway(0x0189A8C0)), "DHCP little endian");
Check(AndroidGateway(0)==null, "missing gateway");
Check(AndroidGateway(0x01010101)==null, "public gateway");
Check(PrivateV4(IP("10.2.3.4")), "private A");
Check(PrivateV4(IP("172.31.255.254")), "private B");
Check(!PrivateV4(IP("172.32.0.1")), "public B");
Check(!PrivateV4(IPAddress.IPv6Loopback), "IPv6");
Check(IP("192.168.137.255").Equals(DirectedBroadcast(local,mask)), "/24");
Check(IP("10.1.3.255").Equals(DirectedBroadcast(IP("10.1.2.40"),IP("255.255.254.0"))), "/23");
Check(DirectedBroadcast(local,IP("255.0.0.0"))==null, "broadcast outside private");
Check(DirectedBroadcast(local,IP("255.255.0.192"))==null, "noncontiguous");
Check(DirectedBroadcast(local,IP("255.255.255.254"))==null, "point-to-point");
Check(InSubnet(local,mask,gateway) && !InSubnet(local,mask,IP("192.168.138.1")), "peer subnet");
var targets = Targets(gateway);
Check(targets[0].Equals(gateway) && targets[targets.Count-1].Equals(IPAddress.Broadcast), "gateway priority");
Check(!CaptureAllowed(false,10,10), "approval");
Check(CaptureAllowed(true,14,10), "fresh heartbeat");
Check(!CaptureAllowed(true,14.001,10), "stale heartbeat");
Check(!CaptureAllowed(true,9,10), "clock reversal");
if (checkedCount!=18) throw new Exception("missing cases");
Console.WriteLine("PASS R42 CastLanDiscovery 18/18 .NET, fixture inputs only");
""")
    subprocess.run(["dotnet","run","--project",str(out/"Test.csproj")],check=True,timeout=90)
