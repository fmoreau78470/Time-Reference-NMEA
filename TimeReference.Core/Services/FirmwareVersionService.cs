using System.Management;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;

namespace TimeReference.Core.Services;

/// <summary>
/// Vérifie la version du firmware RP2040 connecté.
/// Le firmware publie sa version dans le numéro de série USB (TRN-FW-x.y.z),
/// lisible via WMI même quand le port COM est occupé par ntpd.
/// </summary>
[SupportedOSPlatform("windows")]
public class FirmwareVersionService
{
    /// <summary>Version minimale attendue du firmware (TRN-FW-x.y.z).</summary>
    public const string ExpectedMinimumVersion = "1.4.0";

    private const string SerialPrefix = "TRN-FW-";
    private static readonly Regex SerialVersionRegex =
        new(Regex.Escape(SerialPrefix) + @"(\d+\.\d+\.\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex ComPortRegex = new(@"\((COM\d+)\)\s*$", RegexOptions.Compiled);

    /// <summary>Informations relevées sur l'interface RP2040 connectée.</summary>
    public class FirmwareInfo
    {
        /// <summary>Port COM associé (ex. COM5), ou null si indéterminé.</summary>
        public string? PortName { get; set; }

        /// <summary>Version annoncée par le firmware (ex. 1.4.0), ou null si le firmware
        /// ne la publie pas (firmware antérieur à 1.4.0 ou périphérique non-RP2040).</summary>
        public string? Version { get; set; }
    }

    /// <summary>
    /// Recherche l'interface RP2040 parmi les ports COM présents et extrait
    /// la version du firmware depuis le numéro de série USB.
    /// Retourne null si aucun périphérique n'annonce sa version.
    /// </summary>
    public FirmwareInfo? GetConnectedFirmware()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT Name, DeviceID FROM Win32_PnPEntity WHERE Name LIKE '%(COM%'");

            foreach (var instance in searcher.Get())
            {
                string? deviceId = null;
                string? name = null;
                try
                {
                    deviceId = instance["DeviceID"]?.ToString();
                    name = instance["Name"]?.ToString();
                }
                finally
                {
                    (instance as IDisposable)?.Dispose();
                }

                if (string.IsNullOrEmpty(deviceId)) continue;

                // Le numéro de série USB est le dernier segment du DeviceID :
                // USB\VID_2E8A&PID_000A\TRN-FW-1.4.0
                string serial = deviceId.Substring(deviceId.LastIndexOf('\\') + 1);
                var match = SerialVersionRegex.Match(serial);
                if (!match.Success) continue;

                return new FirmwareInfo
                {
                    PortName = name is null ? null : ComPortRegex.Match(name) is { Success: true } m ? m.Groups[1].Value : null,
                    Version = match.Groups[1].Value
                };
            }
        }
        catch (Exception ex)
        {
            Logger.Warning($"Recherche du firmware via WMI impossible : {ex.Message}");
        }

        return null;
    }

    /// <summary>Indique si la version détectée est inférieure à la version minimale attendue.</summary>
    public static bool IsOutdated(string detectedVersion)
    {
        return Version.TryParse(detectedVersion, out var detected)
            && detected < Version.Parse(ExpectedMinimumVersion);
    }
}
