using System.Windows;
using System.Windows.Controls;
using MopDisk.App.Services;
using MopDisk.App.ViewModels;
using MopDisk.Core.Ai;

namespace MopDisk.App;

public partial class AiSettingsWindow : Window
{
    private readonly AiAnswerCache _cache;
    private string? _keyUrl;

    public AiSettingsWindow(AiSettings settings, AiAnswerCache cache)
    {
        InitializeComponent();
        _cache = cache;
        Settings = settings;
        PresetList.ItemsSource = AiSettings.Presets;

        EnabledBox.IsChecked = settings.Enabled;
        EndpointBox.Text = settings.Endpoint;
        ModelBox.Text = settings.Model;
        KeyBox.Password = settings.ApiKey;
        UpdateKeyLink();
        EndpointBox.TextChanged += (_, _) => UpdateKeyLink();
    }

    /// <summary>Réglages validés (après « Enregistrer »).</summary>
    public AiSettings Settings { get; private set; }

    private AiSettings ReadForm() => new()
    {
        Enabled = EnabledBox.IsChecked == true,
        Endpoint = EndpointBox.Text.Trim(),
        Model = ModelBox.Text.Trim(),
        ApiKey = KeyBox.Password.Trim(),
    };

    private void OnPresetClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.DataContext is not AiProviderPreset preset) return;
        EndpointBox.Text = preset.Endpoint;
        ModelBox.Text = preset.DefaultModel;
        ModelList.ItemsSource = null;
        ModelScroll.Visibility = Visibility.Collapsed;
        EnabledBox.IsChecked = true;
        UpdateKeyLink();
    }

    private void UpdateKeyLink()
    {
        _keyUrl = AiSettings.Presets
            .FirstOrDefault(p => string.Equals(p.Endpoint, EndpointBox.Text.Trim(), StringComparison.OrdinalIgnoreCase))?.KeyUrl;
        KeyLink.Visibility = _keyUrl is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnKeyLinkClick(object sender, RoutedEventArgs e)
    {
        if (_keyUrl is not null) ShellService.OpenUrl(_keyUrl);
    }

    private async void OnTest(object sender, RoutedEventArgs e)
    {
        var settings = ReadForm();
        settings.Enabled = true;
        if (!settings.IsUsable)
        {
            ShowResult("Renseignez une adresse https, un modèle et une clé API.", ok: false);
            return;
        }

        TestButton.IsEnabled = false;
        ShowResult("Test en cours…", ok: true);
        try
        {
            var client = new OpenAiCompatibleClient(MainViewModel.Http, settings);
            var reply = await client.CompleteAsync([AiMessage.User("Réponds seulement : OK")]);
            ShowResult($"Connexion réussie. Réponse : {Truncate(reply, 80)}", ok: true);
        }
        catch (AiException ex)
        {
            ShowResult(ex.Message, ok: false);
        }
        catch (TaskCanceledException)
        {
            ShowResult("Pas de réponse (délai dépassé).", ok: false);
        }
        finally
        {
            TestButton.IsEnabled = true;
        }
    }

    private async void OnLoadModels(object sender, RoutedEventArgs e)
    {
        var settings = ReadForm();
        settings.Enabled = true;
        settings.Model = "x"; // le modèle n'est pas nécessaire pour lister
        if (!settings.IsUsable)
        {
            ShowResult("Renseignez d'abord l'adresse https et la clé API.", ok: false);
            return;
        }

        LoadModelsButton.IsEnabled = false;
        try
        {
            var models = await new OpenAiCompatibleClient(MainViewModel.Http, settings).ListModelsAsync();
            ModelList.ItemsSource = models;
            ModelScroll.Visibility = models.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            ShowResult(models.Count > 0 ? $"{models.Count} modèles disponibles : cliquez pour choisir." : "Aucun modèle renvoyé par l'API.", ok: models.Count > 0);
        }
        catch (AiException ex)
        {
            ShowResult(ex.Message, ok: false);
        }
        catch (TaskCanceledException)
        {
            ShowResult("Pas de réponse (délai dépassé).", ok: false);
        }
        finally
        {
            LoadModelsButton.IsEnabled = true;
        }
    }

    private void OnModelClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.DataContext is string model) ModelBox.Text = model;
    }

    private void OnClearCache(object sender, RoutedEventArgs e)
    {
        _cache.Clear();
        ShowResult("Cache vidé.", ok: true);
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        Settings = ReadForm();
        DialogResult = true;
    }

    private void ShowResult(string text, bool ok)
    {
        TestResult.Text = text;
        TestResult.Foreground = (System.Windows.Media.Brush)FindResource(ok ? "TextBrush" : "DangerBrush");
        TestResult.Visibility = Visibility.Visible;
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max] + "…";
}
