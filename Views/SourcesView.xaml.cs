using System.Windows;
using System.Windows.Media;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Threading;
using System.Windows.Controls;

namespace WPFLLM.Views;

public partial class SourcesView : UserControl
{
    public SourcesView() => InitializeComponent();

    private void ClipBanner(object sender, SizeChangedEventArgs e) =>
        ((Grid)sender).Clip = new RectangleGeometry(new Rect(e.NewSize), 15, 15);

    private void OnWorkspaceSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (Banner is null) return;
        var compact = e.NewSize.Height < 750 || e.NewSize.Width < 890;
        Banner.Height = Sky.Height = compact ? 130 : 187;
        Sky.Width = compact ? 338 : 484;
        Headline.FontSize = compact ? 24 : 31;
        Subtitle.FontSize = compact ? 13 : 15;
        Subtitle.LineHeight = compact ? 18 : 22;
        Subtitle.MaxWidth = compact ? 337 : 410;
        ScrollToQuote();
    }

    private void RevealQuote(object sender, DataTransferEventArgs e) => ScrollToQuote();

    private void ScrollToQuote() => Dispatcher.InvokeAsync(() =>
    {
        if (SourceScroll is null || MarkedText is null || !IsVisible || MarkedText.Text.Length == 0) return;
        SourceScroll.UpdateLayout();
        var start = MarkedText.ContentStart.GetCharacterRect(LogicalDirection.Forward);
        var end = MarkedText.ContentEnd.GetCharacterRect(LogicalDirection.Backward);
        if (start.IsEmpty || end.IsEmpty) return;
        var padding = Math.Max(0, (SourceScroll.ViewportHeight - (end.Bottom - start.Top)) / 2);
        SourceScroll.ScrollToVerticalOffset(Math.Max(0, start.Top - padding));
    }, DispatcherPriority.Loaded);

    public void FocusSearch()
    {
        SearchBox.Focus();
        SearchBox.SelectAll();
    }
}
