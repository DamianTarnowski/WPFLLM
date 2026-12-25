using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using WPFLLM.ViewModels;

namespace WPFLLM.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        ((MainViewModel)DataContext).SourcesViewModel.OpenSettings += () =>
            Dispatcher.InvokeAsync(Preferences.ShowMemory, DispatcherPriority.Loaded);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
    }

    private void OnShortcut(object sender, KeyEventArgs args)
    {
        if (Keyboard.Modifiers != ModifierKeys.Control || args.Key != Key.K) return;
        args.Handled = true;
        Sections.SelectedIndex = 0;
        Dispatcher.InvokeAsync(Sources.FocusSearch);
    }
}
