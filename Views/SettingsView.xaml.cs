using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using WPFLLM.ViewModels;

namespace WPFLLM.Views;

public partial class SettingsView : UserControl
{
    private bool _sync;

    internal void ShowMemory()
    {
        if (!IsVisible) return;
        UpdateLayout();
        MemoryEnabled.Focus();
        var top = MemoryHeading.TranslatePoint(new Point(), PreferencesScroll).Y;
        PreferencesScroll.ScrollToVerticalOffset(Math.Max(0, PreferencesScroll.VerticalOffset + top - 40));
    }

    public SettingsView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is SettingsViewModel old) old.PropertyChanged -= OnModelChanged;
            if (e.NewValue is SettingsViewModel current)
            {
                current.PropertyChanged += OnModelChanged;
                UpdateFields(current);
            }
        };
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (sender is SettingsViewModel model && args.PropertyName is nameof(model.ApiKey) or nameof(model.MemoryKey))
            UpdateFields(model);
    }

    private void UpdateFields(SettingsViewModel model)
    {
        _sync = true;
        try
        {
            if (ProviderKey.Password != model.ApiKey) ProviderKey.Password = model.ApiKey;
            if (MemoryCredential.Password != model.MemoryKey) MemoryCredential.Password = model.MemoryKey;
        }
        finally { _sync = false; }
    }

    private void OnKeyEdited(object sender, RoutedEventArgs args)
    {
        if (_sync || DataContext is not SettingsViewModel model) return;
        if (sender == ProviderKey) model.ApiKey = ProviderKey.Password;
        else if (sender == MemoryCredential) model.MemoryKey = MemoryCredential.Password;
    }
}
