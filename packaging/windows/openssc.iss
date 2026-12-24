; The Windows installer. build.ps1 passes AppDir, OutDir, Version and NumericVersion.
; It installs for the current user, so it needs no administrator rights.

[Setup]
; Never change the AppId: it is how Setup finds an earlier version to replace.
AppId={{7D0B5B0E-3C0F-4B57-9C55-2E8F6B1D4A93}
AppName=OpenSSC
AppVersion={#Version}
AppVerName=OpenSSC {#Version}
AppPublisher=OpenSSC contributors
AppPublisherURL=https://github.com/ChipKemono/OpenSSC
AppSupportURL=https://github.com/ChipKemono/OpenSSC/issues
VersionInfoVersion={#NumericVersion}
DefaultDirName={autopf}\OpenSSC
DefaultGroupName=OpenSSC
DisableProgramGroupPage=yes
DisableDirPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
; The name OpenSSC holds while it runs (StartupOptions.MutexName), so Setup asks to close it first.
AppMutex=Local\OpenSSC.SingleInstance
LicenseFile=..\..\LICENSE
SetupIconFile=..\..\src\OpenSSC\Assets\openssc.ico
UninstallDisplayIcon={app}\OpenSSC.exe
OutputDir={#OutDir}
OutputBaseFilename=OpenSSC-{#Version}-windows-x64-setup
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern

[Tasks]
Name: desktopicon; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#AppDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\OpenSSC"; Filename: "{app}\OpenSSC.exe"
Name: "{autodesktop}\OpenSSC"; Filename: "{app}\OpenSSC.exe"; Tasks: desktopicon

[Registry]
; "Start with Windows" is turned on in the app itself; uninstalling removes it.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "OpenSSC"; Flags: dontcreatekey uninsdeletevalue

[Run]
Filename: "{app}\OpenSSC.exe"; Description: "{cm:LaunchProgram,OpenSSC}"; Flags: nowait postinstall skipifsilent
