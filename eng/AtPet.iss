; Built by installer.ps1 from the self-contained WinUI publish directory.
#define Brand "..\src\AtPet.WinUI\Assets\TitleIcon.png"

[Setup]
AppId=Ni-ShuWu.At-Pet
AppName=At-Pet
AppVersion={#AppVersion}
AppPublisher=Ni-ShuWu
AppPublisherURL=https://github.com/At-PetAdmin/At-Pet
VersionInfoVersion={#VersionCode}
VersionInfoProductTextVersion={#AppVersion}
PrivilegesRequired=lowest
MinVersion=10.0.17763
#if Arch == "arm64"
ArchitecturesAllowed=arm64
ArchitecturesInstallIn64BitMode=arm64
#else
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
#endif
DefaultDirName={localappdata}\Programs\At-Pet
DisableProgramGroupPage=yes
DisableDirPage=auto
UsePreviousAppDir=yes
UninstallDisplayIcon={app}\AtPet.exe
UninstallDisplayName=At-Pet
AppMutex=Local\Ni-ShuWu.At-Pet.Running
SetupMutex=Local\Ni-ShuWu.At-Pet.Setup
CloseApplications=no
SetupIconFile=..\src\AtPet.WinUI\Assets\AppIcon.ico
WizardStyle=modern dynamic windows11
WizardSizePercent=100
WizardSmallImageFile={#Brand}
WizardSmallImageFileDynamicDark={#Brand}
WizardSmallImageBackColor=none
WizardSmallImageBackColorDynamicDark=none
WizardImageFile={#Brand}
WizardImageFileDynamicDark={#Brand}
WizardImageBackColor=none
WizardImageBackColorDynamicDark=none
Compression=lzma2
SolidCompression=yes
#ifdef Sign
SignTool=atpet
SignedUninstaller=yes
#endif

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "zh"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[Files]
Source: "{#Payload}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{userprograms}\At-Pet"; Filename: "{app}\AtPet.exe"
Name: "{userdesktop}\At-Pet"; Filename: "{app}\AtPet.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\AtPet.exe"; Description: "{cm:LaunchProgram,At-Pet}"; Flags: postinstall nowait skipifsilent

[Messages]
en.WizardSelectTasks=Shortcuts
zh.WizardSelectTasks=快捷方式
en.SelectTasksDesc=Where would you like to open At-Pet?
zh.SelectTasksDesc=你想从哪里打开 At-Pet？
en.SelectTasksLabel2=At-Pet will appear in the Start menu. You can also add a desktop shortcut.
zh.SelectTasksLabel2=At-Pet 会添加到开始菜单。你也可以在桌面上创建快捷方式。
en.ReadyLabel2a=Click Install to continue.
zh.ReadyLabel2a=点击“安装”继续。
zh.ReadyLabel2b=点击“安装”继续。
en.FinishedHeadingLabel=At-Pet is ready
zh.FinishedHeadingLabel=At-Pet 安装完成
en.FinishedLabel=Open At-Pet from the Start menu at any time. Right-click your pet or the tray icon to access settings.
zh.FinishedLabel=可以从开始菜单打开 At-Pet。右键点击桌宠或托盘图标，即可打开设置。
en.ClickFinish=Click Finish to close the installer.
zh.ClickFinish=点击“完成”关闭安装程序。
en.SetupAppRunningError=Quit At-Pet from its tray menu, then click OK to continue installing.
zh.SetupAppRunningError=请先右键点击托盘中的 At-Pet 图标，选择“退出”，再点击“确定”继续安装。
en.UninstallAppRunningError=Quit At-Pet from its tray menu, then click OK to continue uninstalling.
zh.UninstallAppRunningError=请先右键点击托盘中的 At-Pet 图标，选择“退出”，再点击“确定”继续卸载。
en.ConfirmUninstall=Uninstall At-Pet with the options you selected?
zh.ConfirmUninstall=确认按所选设置卸载 At-Pet 吗？

[CustomMessages]
en.ExistingFolder=Installation folder
zh.ExistingFolder=安装目录
en.Newer=A newer version of At-Pet is installed. Download the latest installer to continue.
zh.Newer=已安装更高版本的 At-Pet。请下载最新的安装程序。
en.Upgrade=Update At-Pet from %1 to %2
zh.Upgrade=将 At-Pet 从 %1 升级到 %2
en.Repair=Reinstall At-Pet %1
zh.Repair=重新安装 At-Pet %1
en.Kept=Your pets, quotes, settings and Agent connections will be kept.
zh.Kept=将保留你的桌宠、语录、个人设置和 Agent 连接。
en.Options=Uninstall At-Pet
zh.Options=卸载 At-Pet
en.Keep=Keep my pets, quotes and settings
zh.Keep=保留我的桌宠、语录和个人设置
en.Explain=Clear this box to permanently delete imported pets, quotes and settings for this account, including pets shared with other At-Pet clients.
zh.Explain=取消勾选将永久删除当前用户导入的桌宠、语录和设置，其他 At-Pet 客户端共用的桌宠也会被删除。
en.Agents=Agent hooks, plugins and API credentials are kept. Disconnect Agents separately if you no longer use At-Pet.
zh.Agents=Agent 钩子、插件和 API 密钥将保留。如果不再使用 At-Pet，请另行断开 Agent 连接。
en.Incomplete=Some pet data could not be removed. Check %1.
zh.Incomplete=部分桌宠数据未能删除，请检查 %1。

[Code]
var
  RemoveProfile: Boolean;

function InitializeSetup: Boolean;
var
  Existing, Incoming: Int64;
begin
  Result := True;
  if StrToVersion(GetPreviousData('VersionCode', ''), Existing) and
     StrToVersion('{#VersionCode}', Incoming) and (ComparePackedVersion(Existing, Incoming) > 0) then
  begin
    SuppressibleMsgBox(CustomMessage('Newer'), mbError, MB_OK, IDOK);
    Result := False;
  end;
end;

procedure InitializeWizard;
var
  ContentLeft, Size: Integer;
begin
  // The default artwork panel is tall. Keep the square app icon beside the heading at any DPI.
  Size := ScaleX(52);
  ContentLeft := ScaleX(24) + Size + ScaleX(16);
  with WizardForm do
  begin
    WizardSmallBitmapImage.SetBounds(MainPanel.ClientWidth - ScaleX(60), ScaleY(8), ScaleX(42), ScaleX(42));
    WizardBitmapImage2.Anchors := [akLeft, akTop];
    WizardBitmapImage2.SetBounds(ScaleX(24), FinishedHeadingLabel.Top, Size, Size);
    FinishedHeadingLabel.Left := ContentLeft;
    FinishedLabel.Left := ContentLeft;
    RunList.Left := ContentLeft;
    YesRadio.Left := ContentLeft;
    NoRadio.Left := ContentLeft;
    FinishedHeadingLabel.Width := FinishedPage.ClientWidth - ContentLeft - ScaleX(24);
    FinishedLabel.Width := FinishedHeadingLabel.Width;
  end;
end;

procedure RegisterPreviousData(PreviousDataKey: Integer);
begin
  SetPreviousData(PreviousDataKey, 'VersionCode', '{#VersionCode}');
  SetPreviousData(PreviousDataKey, 'DisplayVersion', '{#AppVersion}');
end;

function UpdateReadyMemo(Space, NewLine, MemoUserInfoInfo, MemoDirInfo, MemoTypeInfo,
  MemoComponentsInfo, MemoGroupInfo, MemoTasksInfo: String): String;
var
  Previous: String;
begin
  Result := MemoDirInfo;
  if MemoTasksInfo <> '' then Result := Result + NewLine + NewLine + MemoTasksInfo;
  Previous := GetPreviousData('DisplayVersion', '');
  if Previous = '' then Exit;
  Result := CustomMessage('Kept') + NewLine + NewLine + CustomMessage('ExistingFolder') +
    NewLine + Space + WizardDirValue;
end;

procedure CurPageChanged(PageID: Integer);
var
  Previous: String;
begin
  if PageID <> wpReady then Exit;
  Previous := GetPreviousData('DisplayVersion', '');
  if Previous = '' then Exit;
  if Previous = '{#AppVersion}' then
    WizardForm.PageNameLabel.Caption := FmtMessage(CustomMessage('Repair'), [Previous])
  else
    WizardForm.PageNameLabel.Caption := FmtMessage(CustomMessage('Upgrade'), [Previous, '{#AppVersion}']);
end;

function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := (PageID = wpSelectTasks) and (GetPreviousData('VersionCode', '') <> '');
end;

function InitializeUninstall: Boolean;
var
  Form: TSetupForm;
  Keep: TNewCheckBox;
  Info: TNewStaticText;
  Next, Cancel: TNewButton;
begin
  Result := True;
  if UninstallSilent then Exit;
  Form := CreateCustomForm(410, 196, True, True);
  try
    Form.ClientWidth := ScaleX(410);
    Form.ClientHeight := ScaleY(196);
    Form.Caption := CustomMessage('Options');
    Keep := TNewCheckBox.Create(Form);
    Keep.Parent := Form;
    Keep.SetBounds(ScaleX(20), ScaleY(16), ScaleX(370), ScaleY(24));
    Keep.Caption := CustomMessage('Keep');
    Keep.Checked := True;
    Info := TNewStaticText.Create(Form);
    Info.Parent := Form;
    Info.AutoSize := False;
    Info.WordWrap := True;
    Info.SetBounds(ScaleX(20), ScaleY(46), ScaleX(370), ScaleY(100));
    Info.Caption := CustomMessage('Explain') + #13#10#13#10 + CustomMessage('Agents');
    Next := TNewButton.Create(Form);
    Next.Parent := Form;
    Next.SetBounds(ScaleX(218), ScaleY(156), ScaleX(82), ScaleY(25));
    Next.Caption := SetupMessage(msgButtonNext);
    Next.ModalResult := mrOK;
    Next.Default := True;
    Cancel := TNewButton.Create(Form);
    Cancel.Parent := Form;
    Cancel.SetBounds(ScaleX(308), ScaleY(156), ScaleX(82), ScaleY(25));
    Cancel.Caption := SetupMessage(msgButtonCancel);
    Cancel.ModalResult := mrCancel;
    Cancel.Cancel := True;
    Result := Form.ShowModal = mrOK;
    RemoveProfile := Result and not Keep.Checked;
  finally
    Form.Free;
  end;
end;

// Only remove data owned by the pet library. Do not follow a redirected profile.
function Linked(const Path: String): Boolean;
var
  Entry: TFindRec;
begin
  Result := False;
  if FindFirst(Path, Entry) then
  begin
    Result := Entry.Attributes and $400 <> 0;
    FindClose(Entry);
  end;
end;

procedure CurUninstallStepChanged(Step: TUninstallStep);
var
  Root: String;
  Ok: Boolean;
begin
  if (Step <> usPostUninstall) or not RemoveProfile then Exit;
  Root := ExpandConstant('{userappdata}\Ni-ShuWu\At-Pet');
  Ok := not Linked(ExtractFileDir(Root)) and not Linked(Root);
  if Ok then
  begin
    DeleteFile(Root + '\settings.json');
    DeleteFile(Root + '\settings.json.bak');
    DeleteFile(Root + '\quotes.json');
    if not Linked(Root + '\pet-quotes') then DelTree(Root + '\pet-quotes', True, True, True);
    if not Linked(Root + '\pets') then DelTree(Root + '\pets', True, True, True);
    Ok := not (FileExists(Root + '\settings.json') or FileExists(Root + '\settings.json.bak') or
      FileExists(Root + '\quotes.json') or DirExists(Root + '\pets') or DirExists(Root + '\pet-quotes'));
  end;
  if not Ok then MsgBox(FmtMessage(CustomMessage('Incomplete'), [Root]), mbInformation, MB_OK);
end;
