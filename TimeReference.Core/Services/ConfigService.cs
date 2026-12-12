using System;
using System.IO;
using System.Text.Json;
using TimeReference.Core.Models;

namespace TimeReference.Core.Services;

public class ConfigService
{
    private readonly string _configPath;

    public ConfigService(string fileName = "config.json")
    {
        // Le fichier sera stocké à côté de l'exécutable (.exe)
        _configPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, fileName);
    }

    public AppConfig Load()
    {
        if (!File.Exists(_configPath))
        {
            return new AppConfig(); // Retourne les valeurs par défaut si pas de fichier
        }

        try
        {
            string json = File.ReadAllText(_configPath);
            var config = JsonSerializer.Deserialize<AppConfig>(json);
            return config ?? new AppConfig();
        }
        catch
        {
            // En cas de fichier corrompu, on repart sur une config neuve
            return new AppConfig(); 
        }
    }

    public void Save(AppConfig config)
    {
        var options = new JsonSerializerOptions { WriteIndented = true };
        string json = JsonSerializer.Serialize(config, options);

        // Écriture atomique : fichier temporaire puis remplacement, pour ne jamais
        // laisser un config.json corrompu en cas de coupure pendant l'écriture.
        string tmpPath = _configPath + ".tmp";
        File.WriteAllText(tmpPath, json);

        if (File.Exists(_configPath))
        {
            File.Replace(tmpPath, _configPath, destinationBackupFileName: null);
        }
        else
        {
            File.Move(tmpPath, _configPath);
        }
    }
}
