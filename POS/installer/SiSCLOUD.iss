; Instalador de SiSCLOUD Point Of Sale con la página de comandas.

#define MyAppName "SiSCLOUD Point Of Sale"
#define MyAppVersion "1.0.0"
#define MyAppPublisher "La Ben"
#define MyAppExeName "SiSCLOUD.exe"

[Setup]
AppId={{A7C4E2B1-6F08-4D55-9A31-0C8E5B7D2F64}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\SiSCLOUD Point Of Sale
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
OutputDir=..\dist
OutputBaseFilename=SiSCLOUD-Setup
Compression=lzma
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
PrivilegesRequired=admin
UninstallDisplayIcon={app}\siscloud.ico
SetupLogging=yes
SetupIconFile=..\src\SiSCLOUD.Pos.Desktop\Assets\siscloud.ico

[Languages]
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"

[Files]
Source: "..\dist\win-x64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\src\SiSCLOUD.Pos.Desktop\Assets\siscloud.ico"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\siscloud.ico"
Name: "{commondesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"; IconFilename: "{app}\siscloud.ico"
Name: "{commonstartup}\SiSCLOUD Comanda"; Filename: "{app}\Comanda\SiSCLOUD.Comanda.exe"; WorkingDir: "{app}\Comanda"

[Run]
Filename: "{sys}\ie4uinit.exe"; Parameters: "-show"; Flags: runhidden
Filename: "{app}\{#MyAppExeName}"; Description: "Configurar SQL Server y abrir la caja"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "netsh"; Parameters: "advfirewall firewall delete rule name=""SiSCLOUD Comanda"""; Flags: runhidden

[Code]
procedure OpenComandaPort();
var
  ResultCode: Integer;
begin
  Exec('netsh', 'advfirewall firewall delete rule name="SiSCLOUD Comanda"', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  if (not Exec('netsh', 'advfirewall firewall add rule name="SiSCLOUD Comanda" dir=in action=allow protocol=TCP localport=5080', '', SW_HIDE, ewWaitUntilTerminated, ResultCode)) or (ResultCode <> 0) then
    MsgBox('No se pudo abrir el puerto 5080 de la comanda en el firewall de Windows.', mbError, MB_OK);
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
  begin
    OpenComandaPort();
    if FileExists(ExpandConstant('{pf}\Norton\Suite\NortonUI.exe')) then
      MsgBox('Norton está instalado. El puerto de Windows ya quedó abierto, pero Norton puede seguir bloqueando el celular.' + #13#10 + #13#10 +
        'En Norton: Firewall, Control de programas, agregá SiSCLOUD.Comanda.exe y elegí Permitir.', mbInformation, MB_OK);
  end;
end;
