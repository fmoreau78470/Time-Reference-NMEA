// Création du fichier : d:\Francis\Documents\code\Time reference NMEA\CSharp_Version\TimeReference.Core\Services\WindowsServiceHelper.cs

using System;
using System.ServiceProcess;
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace TimeReference.Core.Services
{
    /// <summary>
    /// Résultat de la détection du service NTP :
    /// Installed = service trouvé, Missing = absence confirmée,
    /// Unknown = présent mais statut indéterminé (accès refusé, SCM indisponible).
    /// </summary>
    public enum ServicePresence
    {
        Installed,
        Missing,
        Unknown
    }

    /// <summary>
    /// État complet du service NTP : présence, statut éventuel et nom réel du service.
    /// </summary>
    public readonly struct NtpServiceState
    {
        public ServicePresence Presence { get; }
        public ServiceControllerStatus? Status { get; }
        public string? ServiceName { get; }

        public NtpServiceState(ServicePresence presence, ServiceControllerStatus? status, string? serviceName)
        {
            Presence = presence;
            Status = status;
            ServiceName = serviceName;
        }
    }

    [SupportedOSPlatform("windows")]
    public static class WindowsServiceHelper
    {
        // Résolution positive uniquement (mise en cache) : si le service n'est
        // pas trouvé, on réénumère aux appels suivants pour détecter une
        // installation ultérieure de Meinberg sans redémarrage de l'application.
        private static string? _cachedNtpServiceName;
        /// <summary>
        /// Redémarre un service Windows donné par son nom (ex: "NTP").
        /// Nécessite des droits d'administrateur.
        /// </summary>
        public static void RestartService(string serviceName)
        {
            using (ServiceController service = new ServiceController(serviceName))
            {
                // Note : Si le service n'est pas installé, une exception sera levée ici.
                
                if (service.Status == ServiceControllerStatus.Running)
                {
                    service.Stop();
                    service.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(15));
                }

                service.Start();
                service.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(15));
            }
        }

        public static void StartService(string serviceName)
        {
            using (ServiceController service = new ServiceController(serviceName))
            {
                if (service.Status != ServiceControllerStatus.Running)
                {
                    service.Start();
                    service.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(15));
                }
            }
        }

        public static void StopService(string serviceName)
        {
            using (ServiceController service = new ServiceController(serviceName))
            {
                if (service.Status != ServiceControllerStatus.Stopped)
                {
                    service.Stop();
                    service.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(15));
                }
            }
        }

        public static ServiceControllerStatus? GetStatus(string serviceName)
        {
            try
            {
                using (ServiceController service = new ServiceController(serviceName))
                {
                    return service.Status;
                }
            }
            catch (InvalidOperationException)
            {
                // Le service n'existe pas
                return null;
            }
            catch
            {
                // Accès refusé ou SCM indisponible : on ne peut pas conclure.
                // Pour le service NTP, utiliser GetNtpServiceState() qui distingue
                // ces cas ; ici on conserve la sémantique historique (null).
                return null;
            }
        }

        /// <summary>
        /// Arrête un service puis le désactive (Start=SERVICE_DISABLED) pour
        /// éviter son redémarrage au reboot ou par déclencheur.
        /// Nécessite des droits d'administrateur.
        /// </summary>
        public static void StopAndDisableService(string serviceName)
        {
            using (ServiceController service = new ServiceController(serviceName))
            {
                if (service.Status != ServiceControllerStatus.Stopped)
                {
                    service.Stop();
                    service.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(15));
                }
            }

            // ServiceController ne permet pas de modifier le type de démarrage :
            // on écrit Start=4 (SERVICE_DISABLED) directement dans le registre.
            using (RegistryKey? key = Registry.LocalMachine.OpenSubKey(
                @"SYSTEM\CurrentControlSet\Services\" + serviceName, writable: true))
            {
                key?.SetValue("Start", 4, RegistryValueKind.DWord);
            }
        }

        /// <summary>
        /// Indique si W32Time est réellement configuré pour synchroniser l'horloge.
        /// Un W32Time démarré mais en Type=NoSync (configuration par défaut hors
        /// domaine) ne discipline pas l'horloge et n'entre pas en conflit avec
        /// le service Meinberg — il ne faut donc pas le signaler.
        /// En cas d'échec de lecture, on reste conservateur (conflit présumé).
        /// </summary>
        public static bool IsW32TimeSyncing()
        {
            try
            {
                using (RegistryKey? key = Registry.LocalMachine.OpenSubKey(
                    @"SYSTEM\CurrentControlSet\Services\W32Time\Parameters"))
                {
                    string? type = key?.GetValue("Type") as string;
                    return !string.Equals(type, "NoSync", StringComparison.OrdinalIgnoreCase);
                }
            }
            catch
            {
                return true;
            }
        }

        /// <summary>
        /// Détection robuste du service NTP (Meinberg) :
        /// 1. Énumération des services (droits minimaux, insensible aux DACL
        ///    restrictives qui font échouer ServiceController.Status) avec
        ///    correspondance sur le nom (NTP, ntpd) ou l'affichage (Meinberg).
        /// 2. Ouverture directe du nom canonique en repli.
        /// Distingue l'absence confirmée d'un statut indéterminé.
        /// </summary>
        public static NtpServiceState GetNtpServiceState()
        {
            string? name = _cachedNtpServiceName;
            bool enumerated = name != null;

            if (name == null)
            {
                try
                {
                    foreach (ServiceController service in ServiceController.GetServices())
                    {
                        using (service)
                        {
                            if (IsNtpService(service))
                            {
                                name = service.ServiceName;
                                _cachedNtpServiceName = name;
                                break;
                            }
                        }
                    }
                    enumerated = true;
                }
                catch
                {
                    // Énumération impossible (SCM indisponible, droits) :
                    // on tentera le nom canonique ci-dessous.
                }
            }

            if (enumerated && name == null)
            {
                // Énumération réussie, aucun service NTP/Meinberg trouvé.
                return new NtpServiceState(ServicePresence.Missing, null, null);
            }

            if (name == null)
            {
                name = "NTP";
            }

            try
            {
                using (ServiceController service = new ServiceController(name))
                {
                    return new NtpServiceState(ServicePresence.Installed, service.Status, name);
                }
            }
            catch (InvalidOperationException)
            {
                return new NtpServiceState(ServicePresence.Missing, null, null);
            }
            catch
            {
                // Service présent mais statut inaccessible (accès refusé, SCM occupé) :
                // ne surtout pas le signaler comme « non installé ».
                return new NtpServiceState(ServicePresence.Unknown, null, name);
            }
        }

        /// <summary>
        /// Retourne le nom réel du service NTP résolu (peut différer de "NTP"),
        /// ou le nom canonique si la résolution n'a rien donné.
        /// </summary>
        public static string GetNtpServiceName()
        {
            return GetNtpServiceState().ServiceName ?? "NTP";
        }

        private static bool IsNtpService(ServiceController service)
        {
            string serviceName = service.ServiceName ?? string.Empty;
            if (serviceName.Equals("NTP", StringComparison.OrdinalIgnoreCase) ||
                serviceName.Equals("ntpd", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            string? displayName = service.DisplayName;
            return displayName != null &&
                   displayName.IndexOf("Meinberg", StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
