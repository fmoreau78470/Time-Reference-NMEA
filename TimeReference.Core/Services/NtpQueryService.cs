using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace TimeReference.Core.Services
{
    public class NtpQueryService
    {
        // Délai au-delà duquel ntpq est considéré comme bloqué
        private static readonly TimeSpan NtpqTimeout = TimeSpan.FromSeconds(5);

        public async Task<string> GetClockVarRawAsync()
        {
            string ntpqPath = ResolveNtpqPath();

            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = ntpqPath,
                    Arguments = "-c clockvar",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                using var process = new Process { StartInfo = psi };
                process.Start();

                // Lecture des deux flux en parallèle : sans cela, un message d'erreur
                // verbeux sur stderr peut remplir le tampon du pipe et figer ntpq.
                var outputTask = process.StandardOutput.ReadToEndAsync();
                var errorTask = process.StandardError.ReadToEndAsync();

                using var cts = new CancellationTokenSource(NtpqTimeout);
                try
                {
                    await process.WaitForExitAsync(cts.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    try { process.Kill(entireProcessTree: true); } catch { }
                    return "Erreur : ntpq n'a pas répondu dans le délai imparti.";
                }

                return await outputTask.ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                return $"Erreur lors de l'exécution de ntpq : {ex.Message}";
            }
        }

        private static string ResolveNtpqPath()
        {
            // Utilisation de @ pour que les \ soient traités comme du texte
            string ntpqPath = @"C:\Program Files (x86)\NTP\bin\ntpq.exe";

            // Vérification si le fichier existe, sinon on tente d'autres chemins
            if (!File.Exists(ntpqPath))
            {
                // Cas Windows 64 bits natif ou installation différente
                if (File.Exists(@"C:\Program Files\NTP\bin\ntpq.exe"))
                {
                    ntpqPath = @"C:\Program Files\NTP\bin\ntpq.exe";
                }
                else
                {
                    // Si introuvable, on espère qu'il est dans le PATH système
                    ntpqPath = "ntpq";
                }
            }

            return ntpqPath;
        }

        // Méthode pour transformer la réponse brute en dictionnaire (clé/valeur)
        public Dictionary<string, string> ParseClockVar(string rawOutput)
        {
            var result = new Dictionary<string, string>();
            if (string.IsNullOrWhiteSpace(rawOutput)) return result;

            // La sortie peut être sur plusieurs lignes
            var lines = rawOutput.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);

            foreach (var line in lines)
            {
                // Format typique : timecode="...", poll=..., noreply=...
                // Découpe en respectant les guillemets (un timecode contient des virgules)
                var parts = SplitRespectingQuotes(line);
                foreach (var part in parts)
                {
                    // Split limité à 2 : conserve les '=' éventuels dans la valeur
                    var kv = part.Split(new[] { '=' }, 2);
                    if (kv.Length == 2)
                    {
                        string value = kv[1].Trim();
                        // On retire les guillemets englobants
                        if (value.Length >= 2 && value.StartsWith('"') && value.EndsWith('"'))
                        {
                            value = value.Substring(1, value.Length - 2);
                        }
                        result[kv[0].Trim()] = value;
                    }
                }
            }
            return result;
        }

        private static string[] SplitRespectingQuotes(string line)
        {
            var result = new List<string>();
            var current = new StringBuilder();
            bool inQuotes = false;

            foreach (char c in line)
            {
                if (c == '"')
                {
                    inQuotes = !inQuotes;
                    current.Append(c);
                }
                else if (c == ',' && !inQuotes)
                {
                    result.Add(current.ToString());
                    current.Clear();
                }
                else
                {
                    current.Append(c);
                }
            }
            result.Add(current.ToString());
            return result.ToArray();
        }

        public string ExtractValue(string rawOutput, string key)
        {
            var dict = ParseClockVar(rawOutput);
            return dict.TryGetValue(key, out var val) ? val : "N/A";
        }
    }
}
