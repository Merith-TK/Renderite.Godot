; Inno Setup 6. Started by package.py, which sets Version, Number and Files
#define Name "Renderite.Godot"
#define Program "Renderite.Godot.exe"
#define Mod "Renderite.Godot.Patches.dll"

[Setup]
AppId={{6B0B5C0E-0C0B-4C53-9E55-5D0F6E1C7A42}
AppName={#Name}
AppVersion={#Version}
AppVerName={#Name} {#Version}
AppPublisher=The Renderite.Godot contributors
VersionInfoVersion={#Number}
; for the current user, so it needs no administrator
PrivilegesRequired=lowest
DefaultDirName={localappdata}\Programs\{#Name}
DisableProgramGroupPage=yes
DefaultGroupName={#Name}
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
UninstallDisplayIcon={app}\{#Program}
WizardStyle=modern
Compression=lzma2/max
SolidCompression=yes

[InstallDelete]
; files of the previous version that this one doesn't have
Type: filesandordirs; Name: "{app}\data_Renderite.Godot_windows_x86_64"

[Files]
Source: "{#Files}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs
Source: "{#Files}\mod\{#Mod}"; DestDir: "{code:GetResonite}\rml_mods"; Flags: ignoreversion

[Tasks]
Name: desktopicon; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[Icons]
Name: "{group}\{#Name} (VR)"; Filename: "{app}\{#Program}"; Parameters: "--resonitepath ""{code:GetResonite}"""; WorkingDir: "{app}"
Name: "{group}\{#Name} (Desktop only)"; Filename: "{app}\{#Program}"; Parameters: "--xr-mode off --resonitepath ""{code:GetResonite}"" --resoniteargs -Screen"; WorkingDir: "{app}"
Name: "{autodesktop}\{#Name} (VR)"; Filename: "{app}\{#Program}"; Parameters: "--resonitepath ""{code:GetResonite}"""; WorkingDir: "{app}"; Tasks: desktopicon
Name: "{autodesktop}\{#Name} (Desktop only)"; Filename: "{app}\{#Program}"; Parameters: "--xr-mode off --resonitepath ""{code:GetResonite}"" --resoniteargs -Screen"; WorkingDir: "{app}"; Tasks: desktopicon

[Code]
const
  LoaderPage = 'https://github.com/resonite-modding-group/ResoniteModLoader#installation';
var
  ResonitePage: TInputDirWizardPage;

function IsResonite(Folder: String): Boolean;
begin
  Result := (Folder <> '') and FileExists(AddBackslash(Folder) + 'Renderite.Host.dll');
end;

{ The library folder in a line of libraryfolders.vdf like "path"  "D:\\SteamLibrary", or nothing }
function GetLibrary(Line: String): String;
var
  Start: Integer;
begin
  Result := '';
  Line := Trim(Line);
  if Pos('"path"', Lowercase(Line)) <> 1 then Exit;
  Delete(Line, 1, Length('"path"'));
  Start := Pos('"', Line);
  if Start = 0 then Exit;
  Delete(Line, 1, Start);
  Start := Pos('"', Line);
  if Start = 0 then Exit;
  Result := Copy(Line, 1, Start - 1);
  StringChangeEx(Result, '\\', '\', True);
end;

function FindIn(Library: String): String;
begin
  Result := AddBackslash(Library) + 'steamapps\common\Resonite';
  if not IsResonite(Result) then Result := '';
end;

function FindResonite: String;
var
  Steam: String;
  Lines: TArrayOfString;
  I: Integer;
begin
  if not RegQueryStringValue(HKCU, 'Software\Valve\Steam', 'SteamPath', Steam) then
    Steam := ExpandConstant('{commonpf32}\Steam');
  StringChangeEx(Steam, '/', '\', True);
  Result := FindIn(Steam);
  if (Result = '') and LoadStringsFromFile(AddBackslash(Steam) + 'steamapps\libraryfolders.vdf', Lines) then
    for I := 0 to GetArrayLength(Lines) - 1 do
      if (Result = '') and (GetLibrary(Lines[I]) <> '') then
        Result := FindIn(GetLibrary(Lines[I]));
end;

function GetResonite(Param: String): String;
begin
  Result := RemoveBackslashUnlessRoot(ResonitePage.Values[0]);
end;

procedure InitializeWizard;
begin
  ResonitePage := CreateInputDirPage(wpWelcome, 'Resonite', 'Where is Resonite installed?',
    'Renderite.Godot starts Resonite from this folder, and a mod that it needs is copied to its "rml_mods" folder.', False, '');
  ResonitePage.Add('');
  { /RESONITE="folder" is for silent installs }
  ResonitePage.Values[0] := ExpandConstant('{param:RESONITE|}');
  if ResonitePage.Values[0] = '' then ResonitePage.Values[0] := FindResonite;
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  if (CurPageID = ResonitePage.ID) and not IsResonite(ResonitePage.Values[0]) then
  begin
    SuppressibleMsgBox('Resonite isn''t in this folder. Choose the one with Resonite.exe in it. If you don''t have Resonite yet, install it with Steam first.', mbError, MB_OK, IDOK);
    Result := False;
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if not IsResonite(ResonitePage.Values[0]) then Result := 'Resonite wasn''t found.';
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  Error: Integer;
begin
  if (CurStep = ssPostInstall)
    and not FileExists(GetResonite('') + '\Libraries\ResoniteModLoader.dll')
    and not FileExists(GetResonite('') + '\ResoniteModLoader.dll') then
    if SuppressibleMsgBox('ResoniteModLoader isn''t installed yet. Without it most things in the game look wrong.' + #13#10#13#10 +
      'Open the page with the instructions now?', mbConfirmation, MB_YESNO, IDNO) = IDYES then
      ShellExec('open', LoaderPage, '', '', SW_SHOWNORMAL, ewNoWait, Error);
end;
