using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Text.Json;

namespace TimeReference.Core.Services
{
    public class TranslationManager : INotifyPropertyChanged
    {
        private static TranslationManager? _instance;
        private static readonly object InstanceLock = new();

        public static TranslationManager Instance
        {
            get
            {
                if (_instance == null)
                {
                    lock (InstanceLock)
                    {
                        _instance ??= new TranslationManager();
                    }
                }
                return _instance;
            }
        }

        private Dictionary<string, string> _translations = new();

        public event PropertyChangedEventHandler? PropertyChanged;

        private TranslationManager() { }

        public string CurrentLanguage { get; private set; } = "fr";

        public void LoadLanguage(string cultureCode)
        {
            CurrentLanguage = cultureCode;
            var dict = LoadDictionary(cultureCode);

            if (dict.Count == 0)
            {
                // Fallback : langue de secours plutôt qu'une interface entière en #CLÉ#
                foreach (var fallback in new[] { "en", "fr" })
                {
                    if (fallback == cultureCode) continue;
                    dict = LoadDictionary(fallback);
                    if (dict.Count > 0)
                    {
                        Logger.Warning($"Fichier de langue '{cultureCode}' introuvable ou invalide : repli sur '{fallback}'.");
                        break;
                    }
                }
            }

            _translations = dict;
            
            // Notifie l'interface que TOUTES les propriétés (indexeur) ont changé
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
        }

        private static Dictionary<string, string> LoadDictionary(string cultureCode)
        {
            // Chemin : TimeReference.App/bin/Debug/netX.X/lang/fr.json
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "lang", $"{cultureCode}.json");

            if (!File.Exists(path))
            {
                return new Dictionary<string, string>();
            }

            try
            {
                string json = File.ReadAllText(path);
                var loaded = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
                return loaded ?? new Dictionary<string, string>();
            }
            catch (Exception ex)
            {
                Logger.Warning($"Erreur de lecture du fichier de langue {cultureCode}.json : {ex.Message}");
                return new Dictionary<string, string>();
            }
        }

        // Indexeur pour le Binding : Text="{Binding [KEY], Source={x:Static ...}}"
        public string this[string key]
        {
            get => _translations.TryGetValue(key, out string? value) ? value : $"#{key}#";
        }
    }
}
