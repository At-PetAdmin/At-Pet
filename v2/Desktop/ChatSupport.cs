using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace AtPet.Desktop;

internal sealed class ChatSettingsTab : Border
{
    readonly PetWindow pet;
    readonly ChatProviderStore providerStore;
    readonly Action onSaved;

    readonly Border providerFrame;
    readonly Border providerBadge;
    readonly TextBlock providerTitle;
    readonly TextBlock helpLabel = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12.5 };
    readonly TextBlock modelLabel = new() { VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock urlLabel = new() { Text = "Base URL", VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock keyLabel = new() { Text = "API Key", VerticalAlignment = VerticalAlignment.Center };
    readonly TextBox modelBox = new();
    readonly TextBox urlBox = new() { PlaceholderText = "https://api.openai.com/v1" };
    readonly TextBox keyBox = new() { PasswordChar = '•' };

    readonly Border promptFrame;
    readonly Border promptBadge;
    readonly TextBlock promptTitle;
    readonly ComboBox petCombo = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    readonly TextBox promptBox = new()
    {
        AcceptsReturn = true,
        TextWrapping = TextWrapping.Wrap,
        MinHeight = 160
    };

    readonly TextBlock statusLabel = new() { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    readonly Button saveBtn = new();

    readonly Dictionary<string, string> drafts = [];
    List<string> petIds = [];
    bool syncing, keyModifiedByUser;

    public ChatSettingsTab(PetWindow pet, Action onSaved)
    {
        this.pet = pet;
        this.onSaved = onSaved;
        providerStore = new ChatProviderStore(pet.DataDirectory);
        Padding = new Thickness(18);

        var loaded = providerStore.Load();
        modelBox.Text = loaded.Model;
        urlBox.Text = loaded.BaseUrl;
        keyBox.Text = loaded.Key;

        var formGrid = new Grid
        {
            ColumnDefinitions = new("Auto,*"),
            RowDefinitions = new("Auto,Auto,Auto"),
            ColumnSpacing = 14,
            RowSpacing = 10
        };
        Grid.SetRow(modelLabel, 0); Grid.SetColumn(modelLabel, 0);
        Grid.SetRow(modelBox, 0); Grid.SetColumn(modelBox, 1);
        Grid.SetRow(urlLabel, 1); Grid.SetColumn(urlLabel, 0);
        Grid.SetRow(urlBox, 1); Grid.SetColumn(urlBox, 1);
        Grid.SetRow(keyLabel, 2); Grid.SetColumn(keyLabel, 0);
        Grid.SetRow(keyBox, 2); Grid.SetColumn(keyBox, 1);
        formGrid.Children.Add(modelLabel);
        formGrid.Children.Add(modelBox);
        formGrid.Children.Add(urlLabel);
        formGrid.Children.Add(urlBox);
        formGrid.Children.Add(keyLabel);
        formGrid.Children.Add(keyBox);

        var providerBody = new StackPanel
        {
            Spacing = 12,
            Children = { helpLabel, formGrid }
        };
        var providerCard = UiTheme.CreateGroupCard("", providerBody, out providerFrame, out providerBadge, out providerTitle);

        var promptBody = new Grid
        {
            RowDefinitions = new("Auto,*"),
            RowSpacing = 10
        };
        Grid.SetRow(petCombo, 0);
        Grid.SetRow(promptBox, 1);
        promptBody.Children.Add(petCombo);
        promptBody.Children.Add(promptBox);
        var promptCard = UiTheme.CreateGroupCard("", promptBody, out promptFrame, out promptBadge, out promptTitle);

        var footer = new Grid
        {
            ColumnDefinitions = new("*,Auto"),
            ColumnSpacing = 12
        };
        Grid.SetColumn(statusLabel, 0);
        Grid.SetColumn(saveBtn, 1);
        footer.Children.Add(statusLabel);
        footer.Children.Add(saveBtn);

        var root = new Grid
        {
            RowDefinitions = new("Auto,*,Auto"),
            RowSpacing = 14
        };
        Grid.SetRow(providerCard, 0);
        Grid.SetRow(promptCard, 1);
        Grid.SetRow(footer, 2);
        root.Children.Add(providerCard);
        root.Children.Add(promptCard);
        root.Children.Add(footer);
        Child = root;

        keyBox.KeyDown += (_, _) => keyModifiedByUser = true;
        modelBox.TextChanged += (_, _) => { if (!syncing) statusLabel.Text = ""; };
        keyBox.TextChanged += (_, _) => { if (!syncing) statusLabel.Text = ""; };
        urlBox.TextChanged += (_, _) =>
        {
            if (syncing) return;
            statusLabel.Text = "";
            // Never silently reuse a saved API key after changing its destination host.
            if (!keyModifiedByUser && !string.IsNullOrEmpty(keyBox.Text))
            {
                syncing = true;
                keyBox.Text = "";
                syncing = false;
                statusLabel.Text = L("已更改 Base URL，请输入对应的密钥。",
                    "Base URL changed. Enter the key for this provider.");
            }
        };

        petCombo.SelectionChanged += (_, _) =>
        {
            if (syncing) return;
            LoadPromptForSelection();
        };
        promptBox.TextChanged += (_, _) =>
        {
            if (syncing || petCombo.SelectedIndex < 0 || petCombo.SelectedIndex >= petIds.Count) return;
            drafts[petIds[petCombo.SelectedIndex]] = promptBox.Text ?? "";
            statusLabel.Text = "";
        };
        saveBtn.Click += (_, _) => Save();

        Retranslate();
    }

    string L(string zh, string en) => pet.L(zh, en);

    public void RefreshPets(IReadOnlyList<(string Id, string Label)> entries, string? preferredId = null)
    {
        syncing = true;
        string? currentId = preferredId ?? (petCombo.SelectedIndex >= 0 && petCombo.SelectedIndex < petIds.Count
            ? petIds[petCombo.SelectedIndex] : pet.Pet.Id);
        petIds = entries.Select(e => e.Id).ToList();
        petCombo.ItemsSource = entries.Select(e => e.Label).ToList();
        int idx = currentId != null ? petIds.IndexOf(currentId) : -1;
        petCombo.SelectedIndex = idx >= 0 ? idx : (petIds.Count > 0 ? 0 : -1);
        syncing = false;
        LoadPromptForSelection();
    }

    public void SelectPet(string petId)
    {
        int idx = petIds.IndexOf(petId);
        if (idx >= 0) petCombo.SelectedIndex = idx;
    }

    void LoadPromptForSelection()
    {
        if (petCombo.SelectedIndex < 0 || petCombo.SelectedIndex >= petIds.Count) return;
        string id = petIds[petCombo.SelectedIndex];
        syncing = true;
        promptBox.Text = drafts.TryGetValue(id, out var draft)
            ? draft
            : pet.Settings.ChatPrompts.GetValueOrDefault(id, "");
        syncing = false;
    }

    void Save()
    {
        var provider = new ChatProvider(modelBox.Text ?? "", urlBox.Text ?? "", keyBox.Text ?? "");
        if (!provider.IsEmpty && !provider.IsValid)
        {
            statusLabel.Text = L(
                "请检查模型 ID、HTTPS 地址和 API Key。仅本机服务可用 HTTP 或留空密钥。",
                "Check the model ID, HTTPS Base URL and API key. Only localhost allows HTTP or an empty key.");
            return;
        }
        if (!providerStore.Save(provider))
        {
            statusLabel.Text = L(
                "无法保存提供商，请检查账户权限和设置目录。",
                "Could not save the provider. Check your account permissions and settings directory.");
            return;
        }

        foreach (var (id, draft) in drafts)
        {
            if (string.IsNullOrWhiteSpace(draft))
                pet.Settings.ChatPrompts.Remove(id);
            else
                pet.Settings.ChatPrompts[id] = draft.Trim();
        }
        pet.Save();
        drafts.Clear();
        keyModifiedByUser = false;
        statusLabel.Text = provider.IsEmpty
            ? L("已清除提供商，提示词已保存。", "Provider cleared. Prompts saved.")
            : L("已保存，双击桌宠即可聊天。", "Saved. Double-click a pet to chat.");
        onSaved();
    }

    public void Retranslate()
    {
        providerTitle.Text = L("模型提供商（所有桌宠共用）", "Shared model provider");
        helpLabel.Text = L(
            "支持兼容 OpenAI 的 Chat Completions 接口。发送消息时，会将对话和当前桌宠的提示词发给提供商。清空下方三项并保存即可停用。",
            "Use an OpenAI-compatible Chat Completions API. Your messages and this pet's prompt go to the provider when you send. Clear all three fields and save to disconnect.");
        modelLabel.Text = L("模型 ID", "Model ID");
        modelBox.PlaceholderText = L("填写提供商给出的模型 ID", "Model ID from your provider");
        keyBox.PlaceholderText = OperatingSystem.IsWindows()
            ? L("密钥由当前 Windows 账户加密保护", "Stored with Windows account protection")
            : L("仅当前系统用户可读", "Stored with user-only file permissions");
        promptTitle.Text = L("桌宠专属系统提示词", "System prompt for each pet");
        promptBox.PlaceholderText = L(
            "写下这只桌宠的性格和说话方式，留空使用默认设定。可以切换桌宠，分别编辑后一起保存。",
            "Describe how this pet should speak and behave. Leave blank for the default companion. You can edit several pets before saving.");
        saveBtn.Content = L("保存对话设置", "Save chat settings");
    }

    public void ApplyPalette(UiPalette p)
    {
        UiTheme.StyleGroupCard(providerFrame, providerBadge, providerTitle, p);
        UiTheme.StyleGroupCard(promptFrame, promptBadge, promptTitle, p);
        helpLabel.Foreground = new SolidColorBrush(p.TextSecondary);
        modelLabel.Foreground = new SolidColorBrush(p.TextSecondary);
        urlLabel.Foreground = new SolidColorBrush(p.TextSecondary);
        keyLabel.Foreground = new SolidColorBrush(p.TextSecondary);
        statusLabel.Foreground = new SolidColorBrush(p.TextSecondary);
        UiTheme.StyleInput(modelBox, p);
        UiTheme.StyleInput(urlBox, p);
        UiTheme.StyleInput(keyBox, p);
        UiTheme.StyleInput(petCombo, p);
        UiTheme.StyleInput(promptBox, p);
        UiTheme.StylePrimaryButton(saveBtn, p);
    }
}

internal sealed class PetChatWindow : Window
{
    const int MaxTurns = 12;
    const int MaxResponseBytes = 1024 * 1024;

    static readonly HttpClient Client = new(new SocketsHttpHandler { AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(90)
    };

    readonly PetWindow pet;
    readonly string petId;
    readonly string petName;
    readonly PetWindow settingsOwner;
    readonly TextBlock headerLabel = new() { FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    readonly Button clearBtn = new();
    readonly Button settingsBtn = new();
    readonly TextBox transcriptBox = new()
    {
        IsReadOnly = true,
        AcceptsReturn = true,
        TextWrapping = TextWrapping.Wrap
    };
    readonly TextBlock statusLabel = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12 };
    readonly TextBox inputBox = new()
    {
        AcceptsReturn = true,
        TextWrapping = TextWrapping.Wrap,
        Height = 76
    };
    readonly Button sendBtn = new();
    readonly Border rootSurface = new() { Padding = new Thickness(16) };

    readonly List<(string Role, string Content)> history = [];
    ChatProvider provider = ChatProvider.Empty;
    string systemPrompt = "";
    CancellationTokenSource? inFlight;

    public PetChatWindow(PetWindow pet, PetWindow settingsOwner, ChatProvider initialProvider)
    {
        this.pet = pet;
        this.settingsOwner = settingsOwner;
        petId = pet.Pet.Id;
        petName = pet.Pet.Name;
        Width = 470;
        Height = 510;
        MinWidth = 360;
        MinHeight = 360;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var topBar = new Grid
        {
            ColumnDefinitions = new("*,Auto,Auto"),
            ColumnSpacing = 8
        };
        Grid.SetColumn(headerLabel, 0);
        Grid.SetColumn(clearBtn, 1);
        Grid.SetColumn(settingsBtn, 2);
        topBar.Children.Add(headerLabel);
        topBar.Children.Add(clearBtn);
        topBar.Children.Add(settingsBtn);

        var composer = new Grid
        {
            ColumnDefinitions = new("*,Auto"),
            ColumnSpacing = 8
        };
        Grid.SetColumn(inputBox, 0);
        Grid.SetColumn(sendBtn, 1);
        composer.Children.Add(inputBox);
        composer.Children.Add(sendBtn);

        var layout = new Grid
        {
            RowDefinitions = new("Auto,*,Auto,Auto"),
            RowSpacing = 10
        };
        Grid.SetRow(topBar, 0);
        Grid.SetRow(transcriptBox, 1);
        Grid.SetRow(statusLabel, 2);
        Grid.SetRow(composer, 3);
        layout.Children.Add(topBar);
        layout.Children.Add(transcriptBox);
        layout.Children.Add(statusLabel);
        layout.Children.Add(composer);
        rootSurface.Child = layout;
        Content = rootSurface;

        clearBtn.Click += (_, _) => ClearChat();
        settingsBtn.Click += (_, _) => settingsOwner.OpenChatSettings(petId);
        sendBtn.Click += async (_, _) =>
        {
            if (inFlight != null) inFlight.Cancel();
            else await SendAsync();
        };
        inputBox.AddHandler(KeyDownEvent, async (_, e) =>
        {
            if (e.Key == Key.Enter && !e.KeyModifiers.HasFlag(KeyModifiers.Shift))
            {
                e.Handled = true;
                if (inFlight == null) await SendAsync();
            }
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);

        Closed += (_, _) =>
        {
            inFlight?.Cancel();
            inFlight = null;
            history.Clear();
        };

        ReloadConfiguration(initialProvider);
    }

    string L(string zh, string en) => pet.L(zh, en);

    public void ReloadConfiguration(ChatProvider next)
    {
        string prompt = settingsOwner.Settings.ChatPrompts.GetValueOrDefault(petId, "");
        if (next != provider || prompt != systemPrompt)
        {
            ClearChat();
            provider = next;
            systemPrompt = prompt;
        }
        headerLabel.Text = $"{petName}  ·  {provider.Model}";
        ToolTip.SetTip(headerLabel, provider.BaseUrl);
        ApplyTheme();
        Retranslate();
        if (!provider.IsValid) Close();
    }

    public void ApplyTheme()
    {
        var p = UiTheme.Resolve(pet.Settings);
        UiTheme.ApplyWindowTheme(this, pet.Settings, p);
        rootSurface.Background = UiTheme.WindowBackdropBrush(p);
        headerLabel.Foreground = new SolidColorBrush(p.Text);
        statusLabel.Foreground = new SolidColorBrush(p.TextSecondary);
        UiTheme.StyleSecondaryButton(clearBtn, p);
        UiTheme.StyleSecondaryButton(settingsBtn, p);
        UiTheme.StylePrimaryButton(sendBtn, p);
        UiTheme.StyleInput(transcriptBox, p);
        UiTheme.StyleInput(inputBox, p);
    }

    public void Retranslate()
    {
        Title = L($"和 {petName} 聊天", $"Chat with {petName}");
        clearBtn.Content = L("清空对话", "Clear");
        settingsBtn.Content = L("设置", "Settings");
        sendBtn.Content = inFlight != null ? L("停止", "Stop") : L("发送", "Send");
        inputBox.PlaceholderText = L("回车发送 · Shift+回车换行", "Enter to send · Shift+Enter for a new line");
        transcriptBox.PlaceholderText = L($"和 {petName} 打个招呼吧！关闭窗口后对话会清空。",
            $"Say hello to {petName}. Closing this window clears the conversation.");
        if (inFlight != null)
            statusLabel.Text = L($"{petName} 正在思考…", $"{petName} is thinking…");
    }

    void ClearChat()
    {
        inFlight?.Cancel();
        inFlight = null;
        history.Clear();
        transcriptBox.Text = "";
        inputBox.Text = "";
        inputBox.IsReadOnly = false;
        statusLabel.Text = "";
        sendBtn.Content = L("发送", "Send");
    }

    void AppendMessage(string speaker, string message)
    {
        string prefix = string.IsNullOrEmpty(transcriptBox.Text) ? "" : "\n\n";
        transcriptBox.Text = (transcriptBox.Text ?? "") + $"{prefix}{speaker}:\n{message}";
        transcriptBox.CaretIndex = transcriptBox.Text.Length;
    }

    async Task SendAsync()
    {
        string text = (inputBox.Text ?? "").Trim();
        var endpoint = provider.Endpoint();
        if (inFlight != null || text.Length == 0 || !provider.IsValid || endpoint == null) return;

        string sys = string.IsNullOrWhiteSpace(systemPrompt)
            ? L($"你是用户的桌宠 {petName}。请用用户的语言，简短、亲切地回复。",
                $"You are {petName}, the user's desktop pet. Reply briefly and warmly in the user's language.")
            : systemPrompt;

        var messages = new List<object>(history.Count + 2) { new { role = "system", content = sys } };
        foreach (var (r, c) in history) messages.Add(new { role = r, content = c });
        messages.Add(new { role = "user", content = text });

        using var cts = new CancellationTokenSource();
        inFlight = cts;
        inputBox.IsReadOnly = true;
        Retranslate();

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, endpoint)
            {
                Content = new StringContent(
                    JsonSerializer.Serialize(new { model = provider.Model, messages, stream = false }),
                    Encoding.UTF8, "application/json")
            };
            if (!string.IsNullOrWhiteSpace(provider.Key))
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", provider.Key.Trim());

            using var resp = await Client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cts.Token);
            cts.Token.ThrowIfCancellationRequested();
            int code = (int)resp.StatusCode;
            if (code is 401 or 403)
            {
                statusLabel.Text = L("访问被拒绝，请检查 API Key 和模型权限。",
                    "Access denied. Check your API key and model access.");
                return;
            }
            if (code == 429)
            {
                statusLabel.Text = L("请求受限，请检查额度或稍后重试。",
                    "Rate limit reached. Check your quota or try later.");
                return;
            }
            if (code is < 200 or >= 300)
            {
                statusLabel.Text = L($"提供商返回 HTTP {code}，请检查 Base URL 和模型 ID。",
                    $"Provider returned HTTP {code}. Check the Base URL and model ID.");
                return;
            }

            await using var stream = await resp.Content.ReadAsStreamAsync(cts.Token);
            using var ms = new MemoryStream();
            byte[] buf = new byte[8192];
            int read;
            while ((read = await stream.ReadAsync(buf, cts.Token)) > 0)
            {
                cts.Token.ThrowIfCancellationRequested();
                ms.Write(buf, 0, read);
                if (ms.Length > MaxResponseBytes)
                {
                    statusLabel.Text = L("回复过长，请尝试缩短问题。",
                        "The reply was too large. Try a shorter question.");
                    return;
                }
            }

            cts.Token.ThrowIfCancellationRequested();
            using var doc = JsonDocument.Parse(ms.ToArray());
            string answer = "";
            if (doc.RootElement.TryGetProperty("choices", out var choices) &&
                choices.ValueKind == JsonValueKind.Array && choices.GetArrayLength() > 0 &&
                choices[0].TryGetProperty("message", out var msgObj) &&
                msgObj.TryGetProperty("content", out var contentEl) &&
                contentEl.ValueKind == JsonValueKind.String)
            {
                answer = (contentEl.GetString() ?? "").Trim();
            }

            if (answer.Length == 0)
            {
                statusLabel.Text = L("未收到文字回复，请确认模型支持 Chat Completions。",
                    "No text reply. Check that the model supports Chat Completions.");
                return;
            }

            history.Add(("user", text));
            history.Add(("assistant", answer));
            while (history.Count > MaxTurns * 2)
            {
                history.RemoveAt(0);
                history.RemoveAt(0);
            }
            AppendMessage(L("我", "You"), text);
            AppendMessage(petName, answer);
            pet.Say(answer);
            inputBox.Text = "";
            statusLabel.Text = "";
        }
        catch (OperationCanceledException)
        {
            if (inFlight != cts) return;
            statusLabel.Text = L("请求已停止或超时，可以重新发送。",
                "Request stopped or timed out. You can send again.");
        }
        catch
        {
            if (inFlight != cts) return;
            statusLabel.Text = L("无法连接，请检查提供商地址和网络。",
                "Could not connect. Check the provider address and network.");
        }
        finally
        {
            // A settings change can start a new conversation before the old request unwinds.
            if (inFlight == cts)
            {
                inFlight = null;
                inputBox.IsReadOnly = false;
                sendBtn.Content = L("发送", "Send");
                inputBox.Focus();
            }
        }
    }
}
