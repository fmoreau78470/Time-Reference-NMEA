using System;
using System.Windows;
using System.Windows.Threading;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Documents;
using System.IO;
using TimeReference.Core.Services;
using TimeReference.Core.Models;

namespace TimeReference.App
{
    public partial class SplashScreenWindow : Window
    {
        private DispatcherTimer? _autoCloseTimer;
        private AppConfig _config;

        public SplashScreenWindow(bool autoClose = true)
        {
            InitializeComponent();

            // Chargement de la configuration pour l'URL
            var configService = new ConfigService();
            _config = configService.Load();
            var config = _config;

            // Récupération dynamique de la version
            var assembly = Assembly.GetExecutingAssembly();
            var version = assembly.GetName().Version;
            TxtVersion.Text = string.Format(TranslationManager.Instance["SPLASH_VERSION"], $"{version?.Major}.{version?.Minor}.{version?.Build}");

            // Récupération dynamique de l'auteur et de la compagnie
            var author = assembly.GetCustomAttribute<AssemblyCopyrightAttribute>()?.Copyright;
            // var company = assembly.GetCustomAttribute<AssemblyCompanyAttribute>()?.Company;

            if (!string.IsNullOrEmpty(author)) TxtAuthor.Text = string.Format(TranslationManager.Instance["SPLASH_AUTHOR"], author);
            // if (!string.IsNullOrEmpty(company)) TxtCompany.Text = $"Compagnie : {company}";

            // --- Affichage Version NTP ---
            var ntpService = new NtpVersionService();
            string? localNtp = ntpService.GetLocalNtpVersion();
            if (!string.IsNullOrEmpty(localNtp))
            {
                TxtVersion.Inlines.Add(new LineBreak());
                TxtVersion.Inlines.Add(new Run(TranslationManager.Instance["SPLASH_NTP_VERSION"]));
                var link = new Hyperlink(new Run(localNtp))
                {
                    NavigateUri = new Uri(config.MeinbergUrl),
                    ToolTip = TranslationManager.Instance["TIP_MEINBERG_SITE"]
                };
                link.RequestNavigate += (s, e) => 
                {
                    try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true }); } catch { }
                    e.Handled = true;
                };
                TxtVersion.Inlines.Add(link);
            }

            if (autoClose)
            {
                // Timer pour fermer automatiquement après 5 secondes
                _autoCloseTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
                _autoCloseTimer.Tick += (s, e) => { _autoCloseTimer.Stop(); Close(); };
                _autoCloseTimer.Start();
            }
            else
            {
                TxtLoading.Visibility = Visibility.Collapsed;
            }

            // Vérification mise à jour en arrière-plan
            Task.Run(async () => 
            {
                // Vérification mise à jour Application (GitHub)
                string? latestAppTag = await GetLatestAppVersionAsync();

                string? remoteNtp = await ntpService.GetLatestMeinbergVersionAsync(config.MeinbergUrl);
                
                // BeginInvoke : la vérification peut se terminer après la fermeture du
                // splash ; un Invoke bloquant ne ferait qu'attendre inutilement.
                await Dispatcher.BeginInvoke(() => 
                {
                    // 1. Mise à jour Application
                    if (!string.IsNullOrEmpty(latestAppTag))
                    {
                        var currentVersion = assembly.GetName().Version;
                        string cleanTag = latestAppTag.TrimStart('v');
                        if (Version.TryParse(cleanTag, out Version? remoteVersion) && currentVersion != null)
                        {
                            if (remoteVersion > currentVersion)
                            {
                                TxtVersion.Inlines.Add(new LineBreak());
                                TxtVersion.Inlines.Add(new Run(string.Format(TranslationManager.Instance["SPLASH_UPDATE_AVAILABLE"], latestAppTag)) { Foreground = Brushes.Magenta, FontWeight = FontWeights.Bold });
                                
                                var link = new Hyperlink(new Run(TranslationManager.Instance["SPLASH_DOWNLOAD_LINK"]))
                                {
                                    NavigateUri = new Uri("https://github.com/fmoreau78470/Time-Reference-NMEA/releases/latest"),
                                    ToolTip = TranslationManager.Instance["TIP_DOWNLOAD_UPDATE"]
                                };
                                link.RequestNavigate += (s, e) => 
                                {
                                    try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true }); } catch { }
                                    e.Handled = true;
                                };
                                TxtVersion.Inlines.Add(link);

                                // On arrête le timer pour laisser l'utilisateur voir
                                if (_autoCloseTimer != null && _autoCloseTimer.IsEnabled)
                                {
                                    _autoCloseTimer.Stop();
                                    TxtLoading.Text = TranslationManager.Instance["SPLASH_NEW_VERSION_DETECTED"];
                                    TxtLoading.Foreground = Brushes.Magenta;
                                    TxtLoading.Visibility = Visibility.Visible;
                                }
                            }
                        }
                    }

                    if (!string.IsNullOrEmpty(remoteNtp) && !string.IsNullOrEmpty(localNtp))
                    {
                        if (NtpVersionService.CompareNtpVersions(remoteNtp, localNtp) > 0)
                        {
                            // Mise à jour disponible
                            TxtVersion.Inlines.Add(new Run(string.Format(TranslationManager.Instance["SPLASH_NTP_UPDATE_AVAILABLE"], remoteNtp)) { Foreground = Brushes.OrangeRed });
                            
                            // Message d'invitation et extension du délai
                            TxtLoading.Inlines.Clear();
                            TxtLoading.Inlines.Add(new Run(TranslationManager.Instance["SPLASH_NTP_UPDATE_RECOMMENDED"]));
                            
                            var link = new Hyperlink(new Run(TranslationManager.Instance["SPLASH_CLICK_HERE"]));
                            link.NavigateUri = new Uri(config.MeinbergUrl);
                            link.RequestNavigate += (s, e) => 
                            {
                                try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true }); } catch { }
                                e.Handled = true;
                            };
                            TxtLoading.Inlines.Add(link);

                            TxtLoading.Foreground = Brushes.OrangeRed;
                            TxtLoading.FontWeight = FontWeights.Bold;
                            TxtLoading.Visibility = Visibility.Visible;

                            if (_autoCloseTimer != null && _autoCloseTimer.IsEnabled)
                            {
                                _autoCloseTimer.Stop();
                                _autoCloseTimer.Interval = TimeSpan.FromSeconds(10);
                                _autoCloseTimer.Start();
                            }
                        }
                        else
                        {
                            // À jour
                            TxtVersion.Inlines.Add(new Run(TranslationManager.Instance["SPLASH_UP_TO_DATE"]) { Foreground = Brushes.Green });
                        }
                    }
                });
            });

        this.Loaded += (s, e) => EnsureVisible();
        }

        private void BtnOk_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void BtnDocLocal_Click(object sender, RoutedEventArgs e)
        {
            // Stratégie Offline : On cherche le site statique local (index.html)
            string subFolder = (_config != null && _config.Language == "en") ? "en" : "";
            string localDoc = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "site", subFolder, "index.html");
            
            if (File.Exists(localDoc))
            {
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(localDoc) { UseShellExecute = true });
                }
                catch (Exception ex) { MessageBox.Show(string.Format(TranslationManager.Instance["MSG_DOC_LOCAL_ERROR"], ex.Message)); }
            }
            else
            {
                MessageBox.Show(string.Format(TranslationManager.Instance["MSG_DOC_LOCAL_NOT_FOUND"], localDoc), TranslationManager.Instance["TITLE_INFORMATION"], MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void BtnDocWeb_Click(object sender, RoutedEventArgs e)
        {
            string docUrl = "https://fmoreau78470.github.io/Time-Reference-NMEA/";
            if (_config != null && _config.Language == "en") docUrl += "en/";
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(docUrl) { UseShellExecute = true }); } catch { }
        }

        private void BtnKofi_Click(object sender, RoutedEventArgs e)
        {
            string supportUrl = "https://ko-fi.com/francismoreau";
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(supportUrl) { UseShellExecute = true });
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

    private async Task<string?> GetLatestAppVersionAsync()
    {
        try
        {
            using var client = new System.Net.Http.HttpClient();
            client.DefaultRequestHeaders.UserAgent.ParseAdd("TimeReferenceNMEA");
            client.Timeout = TimeSpan.FromSeconds(3);
            
            var response = await client.GetStringAsync("https://api.github.com/repos/fmoreau78470/Time-Reference-NMEA/releases/latest");
            
            using var doc = System.Text.Json.JsonDocument.Parse(response);
            if (doc.RootElement.TryGetProperty("tag_name", out var tagElement))
            {
                return tagElement.GetString();
            }
        }
        catch { }
        return null;
    }
    }
}