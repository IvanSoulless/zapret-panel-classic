"""Generate an offline, separate test entry point. Never used by the release build."""
from pathlib import Path
root=Path(__file__).resolve().parent
d=root/'.build'/'fixtures'
d.mkdir(exist_ok=True,parents=True)
s=(root/'ZapretPanel.cs').read_text(encoding='utf8')
a=s.index(' async Task Scan(');b=s.index(' static double Luminance',a)
scan=s[a:b]
for key,value in [('!IsAdmin()','false'),('Engine.ExternalRunning()','TestRun.Active'),('engine.Start(profile)','TestRun.Open()'),('engine.WaitReady(t)','Task.FromResult(true)'),('engine.Running()','TestRun.Active')]:
 assert key in scan
 scan=scan.replace(key,value)
s=s[:a]+scan.replace('catch(Exception e){status','catch(Exception e){Console.WriteLine(e);status')+s[b:]
s=s.replace('YouTubeDns.Check(t)','TestRun.Lookup(t)').replace('Engine.ExternalRunning()','TestRun.Active')
s=s.replace('return Task.Run(()=>Probe(url,t,timeout),t);','return TestRun.Request(url,t);')
s=s.replace('DiagnosticDns.Lookup(t)','Task.FromResult(TestRun.Control)').replace('DiagnosticDns.Measure(diagnosticAddress,t,timeout)','TestRun.Request(YouTubeDns.Url,t)')
assert 'DiagnosticDns.Lookup(' not in s and 'DiagnosticDns.Measure(' not in s
assert 'YouTubeDns.Check(' not in s and '()=>Probe(' not in s
(d/'PanelFixture.cs').write_text(s,encoding='utf8')
