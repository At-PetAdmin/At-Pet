using AtPet.Companion.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AtPet.WinUI.Shell;

/// <summary>Shows a <see cref="Companion.ViewModels.Notice"/> until the user closes it or there is another one.</summary>
public sealed partial class NoticeBar : InfoBar
{
    public static readonly DependencyProperty NoticeProperty = DependencyProperty.Register(
        nameof(Notice), typeof(Notice), typeof(NoticeBar), new PropertyMetadata(null, (bar, _) => ((NoticeBar)bar).Show()));

    public NoticeBar()
    {
        Visibility = Visibility.Collapsed;
        CloseButtonClick += (_, _) => Notice = null;
        // The button that was pressed may be the last thing the window shows.
        SizeChanged += (_, e) => { if (e.PreviousSize.Height == 0) StartBringIntoView(); };
    }

    public Notice? Notice
    {
        get => (Notice?)GetValue(NoticeProperty);
        set => SetValue(NoticeProperty, value);
    }

    void Show()
    {
        // Closing first makes the bar announce itself again when one notice follows another.
        IsOpen = false;
        // A closed bar still counts for the spacing of its neighbours.
        Visibility = Notice == null ? Visibility.Collapsed : Visibility.Visible;
        if (Notice is not { } notice) return;
        (Title, Message) = (notice.Title, notice.Detail);
        Severity = notice.Kind switch
        {
            NoticeKind.Success => InfoBarSeverity.Success,
            NoticeKind.Warning => InfoBarSeverity.Warning,
            _ => InfoBarSeverity.Error
        };
        IsOpen = true;
    }
}
