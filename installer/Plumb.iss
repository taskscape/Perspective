; The build script supplies one version for the app, installer and release asset.
#ifndef AppVersion
  #error Run installer\build-installer.ps1 to supply AppVersion and publish Plumb.
#endif
#define ProjectURL "https://github.com/taskscape/Perspective"

[Setup]
; Retain the same identity and per-user location across upgrades without elevation.
AppId={{C5E41567-00EF-4CC2-832D-38987EB95770}
AppName=Plumb
AppVersion={#AppVersion}
AppPublisher=Taskscape
AppPublisherURL={#ProjectURL}
AppSupportURL={#ProjectURL}/issues
AppUpdatesURL={#ProjectURL}/releases/latest
PrivilegesRequired=lowest
DefaultDirName={localappdata}\Programs\Plumb
DisableProgramGroupPage=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
WizardStyle=modern
SetupIconFile=..\Plumb\Plumb.ico
UninstallDisplayIcon={app}\Plumb.exe
CloseApplications=yes
RestartApplications=no

; Put build numbers in Explorer properties as well as in the download name.
VersionInfoCompany=Taskscape
VersionInfoDescription=Plumb installer
VersionInfoProductName=Plumb
VersionInfoVersion={#AppVersion}.0
VersionInfoProductVersion={#AppVersion}
OutputDir=Output
OutputBaseFilename=Plumb-{#AppVersion}-win-x64-Setup
; Plumb.exe already contains a compressed runtime so avoid a second compression pass.
Compression=none

[Tasks]
; Keep the desktop shortcut optional for users who prefer the Start menu.
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
; Allowlist the single-file build and offline guide to keep other staging files out.
Source: "..\publish\Plumb.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\README.md"; DestDir: "{app}"; DestName: "Plumb-Guide.md"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\Plumb"; Filename: "{app}\Plumb.exe"
Name: "{userdesktop}\Plumb"; Filename: "{app}\Plumb.exe"; Tasks: desktopicon

[Run]
; Offer to open the editor only at the end of interactive installations.
Filename: "{app}\Plumb.exe"; Description: "{cm:LaunchProgram,Plumb}"; Flags: nowait postinstall skipifsilent
