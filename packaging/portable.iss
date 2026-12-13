; One download that extracts the portable payload. It does not register an
; uninstaller, shortcuts, file associations, or the Explorer menu automatically.
#ifndef AppVersion
  #error AppVersion must be supplied by build-installer.ps1
#endif
#ifndef SourceDir
  #error SourceDir must be supplied by build-installer.ps1
#endif
#ifndef OutputDir
  #error OutputDir must be supplied by build-installer.ps1
#endif

[Setup]
AppId=CleanPdf.Portable
AppName=Clean PDF Portable
AppVersion={#AppVersion}
AppPublisher=Clean PDF
VersionInfoVersion={#AppVersion}.0
DefaultDirName={localappdata}\Programs\Clean PDF\{#AppVersion}
DisableDirPage=no
DisableProgramGroupPage=yes
DisableReadyPage=yes
UsePreviousAppDir=no
PrivilegesRequired=lowest
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
MinVersion=10.0.22000
Uninstallable=no
CreateUninstallRegKey=no
SetupIconFile={#SourceDir}\Assets\CleanPdf.ico
InfoBeforeFile=portable-notes.txt
OutputDir={#OutputDir}
OutputBaseFilename=CleanPdf-{#AppVersion}-windows-x64-portable-setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Run]
Filename: "{app}\CleanPdf.exe"; Description: "Open Clean PDF"; Flags: nowait postinstall skipifsilent
