using System;
using System.Linq;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Collections.Generic;
using System.Windows.Controls;
using TimeReference.Core.Models;
using TimeReference.Core.Services;

namespace TimeReference.App
{
    public partial class SettingsWindow : Window
    {
        private readonly ConfigService _configService;
        private AppConfig _config = new AppConfig();

        public SettingsWindow()
        {
            InitializeComponent();
            _configService = new ConfigService();

            // Mise à jour dynamique du label de pourcentage
            SldMiniOpacity.ValueChanged += (s, e) => { if (LblOpacityValue != null) LblOpacityValue.Text = $"{e.NewValue:F0}%"; };
            LoadSettings();
        this.Loaded += (s, e) => EnsureVisible();
        }

        private void LoadSettings()
        {
            try
            {
                _config = _configService.Load();

                TxtSerialPort.Text = _config.SerialPort;
                CmbBaudRate.Text = _config.BaudRate.ToString();
                TxtFudge.Text = _config.Time2Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
                TxtNtpPath.Text = _config.NtpConfPath;
                
                // Chargement des serveurs (Liste -> Texte multiligne)
                if (_config.Servers != null)
                {
                    TxtServers.Text = string.Join(Environment.NewLine, _config.Servers);
                }
                TxtMeinbergUrl.Text = _config.MeinbergUrl;

                // Chargement des paramètres du Mode Mini
                ChkMiniTop.IsChecked = _config.MiniModeAlwaysOnTop;

                // Chargement de la langue
                UpdateLanguageSelectionUI();

                // Assure que l'opacité est dans les bornes du slider et convertit en pourcentage
                double opacityPercent = (_config.MiniModeOpacity >= 0.2 && _config.MiniModeOpacity <= 1.0) ? _config.MiniModeOpacity * 100 : 100;
                SldMiniOpacity.Value = opacityPercent;
                LblOpacityValue.Text = $"{opacityPercent:F0}%";
            }
            catch (Exception ex)
            {
                MessageBox.Show(string.Format(TranslationManager.Instance["MSG_CONFIG_LOAD_ERROR"], ex.Message));
            }
        }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                // Validation explicite des saisies numériques : on refuse la
                // sauvegarde plutôt que d'ignorer silencieusement la valeur.
                if (!int.TryParse(CmbBaudRate.Text, out int baud))
                {
                    MessageBox.Show(TranslationManager.Instance["MSG_INVALID_BAUD"],
                        TranslationManager.Instance["TITLE_ERROR"], MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                if (!double.TryParse(TxtFudge.Text, System.Globalization.NumberStyles.Any,
                    System.Globalization.CultureInfo.InvariantCulture, out double fudge))
                {
                    MessageBox.Show(TranslationManager.Instance["MSG_INVALID_FUDGE"],
                        TranslationManager.Instance["TITLE_ERROR"], MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                _config.SerialPort = TxtSerialPort.Text;
                _config.BaudRate = baud;
                _config.Time2Value = fudge;

                _config.NtpConfPath = TxtNtpPath.Text;

                // Sauvegarde des serveurs (Texte multiligne -> Liste)
                _config.Servers = TxtServers.Text
                    .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(s => s.Trim())
                    .Where(s => !string.IsNullOrWhiteSpace(s))
                    .ToList();

                _config.ServerOptions = "iburst";

                // Validation basique de l'URL
                if (Uri.TryCreate(TxtMeinbergUrl.Text, UriKind.Absolute, out Uri? uriResult)
                    && (uriResult.Scheme == Uri.UriSchemeHttp || uriResult.Scheme == Uri.UriSchemeHttps))
                {
                    _config.MeinbergUrl = TxtMeinbergUrl.Text;
                }
                else
                {
                    MessageBox.Show(TranslationManager.Instance["MSG_INVALID_URL"],
                        TranslationManager.Instance["TITLE_ERROR"], MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                // Sauvegarde des paramètres du mode Mini
                if (ChkMiniTop != null) _config.MiniModeAlwaysOnTop = ChkMiniTop.IsChecked == true;
                if (SldMiniOpacity != null) _config.MiniModeOpacity = SldMiniOpacity.Value / 100.0;

                // Sauvegarde via le service : chemin unique (à côté de l'exe) et
                // écriture atomique. Pas d'écriture supplémentaire relative au CWD
                // (elle créait un second config.json selon le répertoire de lancement).
                _configService.Save(_config);

                DialogResult = true;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(string.Format(TranslationManager.Instance["MSG_SAVE_ERROR"], ex.Message));
            }
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        private void BtnLanguage_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is string lang)
            {
                _config.Language = lang;
                TranslationManager.Instance.LoadLanguage(lang);
                UpdateLanguageSelectionUI();
            }
        }

        private void UpdateLanguageSelectionUI()
        {
            if (BtnLangFr != null) BtnLangFr.Opacity = _config.Language == "fr" ? 1.0 : 0.3;
            if (BtnLangEn != null) BtnLangEn.Opacity = _config.Language == "en" ? 1.0 : 0.3;
        }

        private void BtnMonitor_Click(object sender, RoutedEventArgs e)
        {
            Logger.Info("Ouverture du Moniteur NTP (ClockVar) depuis Paramètres.");
            var monitorWindow = new ClockVarWindow();
            monitorWindow.Owner = this;
            monitorWindow.Closed += (s, args) => Logger.Info("Fermeture du Moniteur NTP (ClockVar).");
            monitorWindow.Show();
        }

        private void BtnTestUrl_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (Uri.TryCreate(TxtMeinbergUrl.Text, UriKind.Absolute, out Uri? uriResult) 
                    && (uriResult.Scheme == Uri.UriSchemeHttp || uriResult.Scheme == Uri.UriSchemeHttps))
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uriResult.AbsoluteUri) { UseShellExecute = true });
                }
                else
                {
                    MessageBox.Show(TranslationManager.Instance["MSG_INVALID_URL"], TranslationManager.Instance["TITLE_ERROR"], MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(string.Format(TranslationManager.Instance["MSG_LINK_ERROR"], ex.Message), TranslationManager.Instance["TITLE_ERROR"], MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void BtnBrowseNtp_Click(object sender, RoutedEventArgs e)
        {
            var openFileDialog = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "Fichiers de configuration (*.conf)|*.conf|Tous les fichiers (*.*)|*.*",
                Title = TranslationManager.Instance["DLG_NTP_FILE_TITLE"]
            };

            if (!string.IsNullOrWhiteSpace(TxtNtpPath.Text) && File.Exists(TxtNtpPath.Text))
            {
                openFileDialog.InitialDirectory = Path.GetDirectoryName(TxtNtpPath.Text);
            }

            if (openFileDialog.ShowDialog() == true)
            {
                TxtNtpPath.Text = openFileDialog.FileName;
            }
        }

        private void BtnFindServers_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://www.ntppool.org") { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show(string.Format(TranslationManager.Instance["MSG_LINK_ERROR"], ex.Message), TranslationManager.Instance["TITLE_ERROR"], MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

    private void EnsureVisible()
    {
        double virtualScreenLeft = SystemParameters.VirtualScreenLeft;
        double virtualScreenTop = SystemParameters.VirtualScreenTop;
        double virtualScreenWidth = SystemParameters.VirtualScreenWidth;
        double virtualScreenHeight = SystemParameters.VirtualScreenHeight;

        bool isOffScreen = (this.Left + this.Width < virtualScreenLeft) ||
                           (this.Left > virtualScreenLeft + virtualScreenWidth) ||
                           (this.Top + this.Height < virtualScreenTop) ||
                           (this.Top > virtualScreenTop + virtualScreenHeight);

        if (isOffScreen)
        {
            this.Left = SystemParameters.WorkArea.Left + (SystemParameters.WorkArea.Width - this.Width) / 2;
            this.Top = SystemParameters.WorkArea.Top + (SystemParameters.WorkArea.Height - this.Height) / 2;
        }
    }
    }
}
