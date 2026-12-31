; Bộ cài SyncMobile cho Windows. Chạy qua build.ps1 (cần Inno Setup 6).
#ifndef SourceDir
  #error Hãy chạy build.ps1, script đó truyền SourceDir
#endif
#define AppVersion "1.0"

[Setup]
AppId={{83B80010-8A89-4126-9281-8D12D0741DD7}
AppName=SyncMobile
AppVersion={#AppVersion}
AppPublisher=SyncMobile
DefaultDirName={autopf}\SyncMobile
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputDir=..\artifacts
OutputBaseFilename=SyncMobile-Setup-{#AppVersion}
SetupIconFile={#IconFile}
UninstallDisplayIcon={app}\SyncMobile.exe
Compression=lzma2/normal
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes

[Tasks]
Name: desktopicon; Description: "Tạo biểu tượng trên màn hình nền"

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion

[Icons]
Name: "{autoprograms}\SyncMobile"; Filename: "{app}\SyncMobile.exe"
Name: "{autodesktop}\SyncMobile"; Filename: "{app}\SyncMobile.exe"; Tasks: desktopicon

[Run]
; Cho điện thoại nối vào, chỉ từ các máy cùng mạng nội bộ.
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""SyncMobile (điện thoại)"""; Flags: runhidden
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall add rule name=""SyncMobile (điện thoại)"" dir=in action=allow protocol=TCP localport=45500 remoteip=localsubnet program=""{app}\SyncMobile.exe"""; Flags: runhidden; StatusMsg: "Đang mở kết nối cho điện thoại..."
Filename: "{app}\SyncMobile.exe"; Description: "Mở SyncMobile"; Flags: nowait postinstall skipifsilent

[UninstallRun]
; Gỡ app không đụng tới folder đồng bộ của người dùng.
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""SyncMobile (điện thoại)"""; Flags: runhidden; RunOnceId: "Firewall"
