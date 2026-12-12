using System;
using System.IO.Ports;
using System.Threading;
using TimeReference.Core.Models;

namespace TimeReference.Core.Services;

public class SerialGpsReader
{
    private SerialPort? _serialPort;
    private Thread? _readThread;
    private CancellationTokenSource? _cts;
    private readonly NmeaParser _parser;

    // Événement déclenché quand une nouvelle donnée GPS est prête
    public event Action<GpsData>? GpsDataReceived;
    
    // Événement pour signaler une erreur (ex: port débranché)
    public event Action<string>? ErrorOccurred;

    public bool IsConnected => _serialPort != null && _serialPort.IsOpen;

    public SerialGpsReader()
    {
        _parser = new NmeaParser();
    }

    public void Start(string portName, int baudRate = 9600)
    {
        Stop(); // Sécurité : on ferme si déjà ouvert

        try
        {
            // Configuration du port série (8 bits de données, pas de parité, 1 bit de stop)
            var port = new SerialPort(portName, baudRate, Parity.None, 8, StopBits.One)
            {
                ReadTimeout = 1000, // Timeout de 1s pour ne pas bloquer indéfiniment
                DtrEnable = true,   // Active le signal DTR (souvent requis pour l'alimentation/réveil)
                RtsEnable = true    // Active le signal RTS
            };
            port.Open();

            // Un token par session de lecture : le thread courant ne peut pas
            // "ressusciter" sur le port d'une session suivante.
            var cts = new CancellationTokenSource();
            _cts = cts;
            _serialPort = port;

            var thread = new Thread(() => ReadLoop(port, cts.Token))
            {
                IsBackground = true // Le thread s'arrête si l'app ferme
            };
            _readThread = thread;
            thread.Start();
        }
        catch (Exception ex)
        {
            ErrorOccurred?.Invoke($"Impossible d'ouvrir {portName}: {ex.Message}");

            // Port jamais ouvert : on libère immédiatement l'instance (pas de fuite de handle)
            try { _serialPort?.Dispose(); } catch { }
            _serialPort = null;
        }
    }

    public void Stop()
    {
        var cts = _cts;
        _cts = null;
        cts?.Cancel();

        var port = _serialPort;
        _serialPort = null;

        // Fermer le port débloque immédiatement un ReadLine en attente
        try { port?.Close(); } catch { }

        var thread = _readThread;
        if (thread != null && thread.IsAlive)
        {
            thread.Join(2000);
        }
        _readThread = null;

        try { port?.Dispose(); } catch { }
    }

    // Boucle de lecture (tant que la session est active)
    private void ReadLoop(SerialPort port, CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                // ReadLine lit jusqu'à trouver un saut de ligne (\n)
                string line = port.ReadLine();
                
                if (!string.IsNullOrWhiteSpace(line))
                {
                    // On décode la ligne
                    var data = _parser.Parse(line);
                    
                    // On prévient l'application qu'on a reçu quelque chose
                    GpsDataReceived?.Invoke(data);
                }
            }
            catch (TimeoutException)
            {
                // C'est normal si le GPS n'envoie rien pendant 1s, on boucle simplement
            }
            catch (Exception ex)
            {
                if (token.IsCancellationRequested) break;

                ErrorOccurred?.Invoke($"Erreur lecture: {ex.Message}");

                // Backoff : évite une boucle de spin à 100% CPU si l'erreur persiste
                // (câble débranché, port en erreur...)
                try { Thread.Sleep(500); } catch (ThreadInterruptedException) { break; }
            }
        }
    }
}
