using AtPet.Companion;
using AtPet.Companion.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AtPet.WinUI.Shell;

public sealed partial class TokensPage : UserControl
{
    readonly ShellDialogs dialogs;
    CancellationTokenSource? running;
    string? executable;
    UiStrings Strings { get; }

    internal TokensPage(UiStrings strings, ShellDialogs dialogs)
    {
        (Strings, this.dialogs) = (strings, dialogs);
        InitializeComponent();
        Refresh();
    }

    void Refresh()
    {
        executable = TokensCli.Find();
        Cli.Description = executable ?? "";
        Install.Visibility = executable == null ? Visibility.Visible : Visibility.Collapsed;
        UpdateButtons();
    }

    void UpdateButtons()
    {
        Login.IsEnabled = Preview.IsEnabled = Upload.IsEnabled = executable != null && running == null;
        DetectButton.IsEnabled = running == null;
        Cancel.Visibility = Progress.Visibility = running != null ? Visibility.Visible : Visibility.Collapsed;
    }

    void Detect(object sender, RoutedEventArgs e) => Refresh();
    void CancelRun(object sender, RoutedEventArgs e) => Stop();
    internal void Stop() => running?.Cancel();

    async void Run(object sender, RoutedEventArgs e)
    {
        if (running != null || executable is not { } path) return;
        var action = ReferenceEquals(sender, Login) ? UsageAction.SignIn :
            ReferenceEquals(sender, Upload) ? UsageAction.Upload : UsageAction.Preview;
        if (action == UsageAction.Upload && !await dialogs.ConfirmAsync(Strings.Get("Shell_Tokens"),
            Strings.Get("Tokens_Confirm"), Strings.Get("Tokens_Send"))) return;
        using var stop = new CancellationTokenSource();
        running = stop;
        UpdateButtons();
        Output.Text = "";
        Status.Text = Strings.Get(action switch
        {
            UsageAction.SignIn => "Tokens_Signing",
            UsageAction.Upload => "Tokens_Uploading",
            _ => "Tokens_Running"
        });
        try
        {
            int code = await TokensCli.RunAsync(path, action, text => Output.Text = text, stop.Token);
            Status.Text = Strings.Get(code == 0 ? "Tokens_Done" : "Tokens_Failed");
        }
        catch (OperationCanceledException) { Status.Text = Strings.Get("Tokens_Stopped"); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            Status.Text = Strings.Get("Tokens_Failed");
            Output.Text = error.Message;
        }
        finally
        {
            running = null;
            UpdateButtons();
        }
    }
}
