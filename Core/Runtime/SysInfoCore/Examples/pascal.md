```pascal
program SysInfoExample;
var i: Integer;
    osName, osVersion, hostName, networkName, networkAddress, diskRoot: String;
begin
  osName := SysInfoOS();
  osVersion := SysInfoOSVersion();
  Writeln('Operating system: ', osName, ' ', osVersion);
  hostName := SysInfoHostName();
  Writeln('Host: ', hostName);
  Writeln('Logical CPUs: ', SysInfoCpuCount());
  Writeln('Available memory: ', SysInfoAvailableMemory():0:0);
  for i := 0 to SysInfoNetworkCount() - 1 do
  begin
    networkName := SysInfoNetworkName(i);
    networkAddress := SysInfoNetworkAddress(i);
    Writeln(networkName, ' ', networkAddress);
  end;
  for i := 0 to SysInfoDiskCount() - 1 do
  begin
    diskRoot := SysInfoDiskRoot(i);
    Writeln(diskRoot, ' free bytes: ', SysInfoDiskFreeBytes(i):0:0);
  end;
end.
```
