/*
* Ce firmware transforme le RP2040 en une horloge de référence (Stratum 0).
* Il lit le flux NMEA du GPS et synchronise l'envoi de la trame `$xxRMC` avec le signal PPS (Pulse Per Second) pour garantir que l'heure reçue par le PC correspond exactement au début de la seconde.
 */

#include <Arduino.h>
#include "Adafruit_TinyUSB.h"

// --- CONFIGURATION ---
const int PPS_PIN = 2;       // Le fil PPS du GPS va sur GP2 (Pin 3)

// Version du firmware : publiée dans le numéro de série USB (TRN-FW-x.y.z)
// et lue par l'application Windows pour détecter les firmwares obsolètes.
// Macro (et non const char*) pour permettre la concaténation de littéraux ci-dessous.
#define FW_VERSION "1.4.3"

// Numéro de série USB : littéral unique construit à la compilation
// (pointeur stable toute la vie du programme, lu à chaque requête descripteur).
const char* USB_SERIAL_NUMBER = "TRN-FW-" FW_VERSION;

// Objet USB CDC standard
Adafruit_USBD_CDC GpsUSB;

// --- VARIABLES GLOBALES ---
volatile bool pps_detected = false;

// Tampon fixe (pas d'allocation dynamique dans la boucle : évite la
// fragmentation du tas sur un fonctionnement 24/7)
char inputBuffer[160];
uint8_t bufLen = 0;
String lastRmc = "";
unsigned long lastRmcTime = 0;

// --- INTERRUPTIONS ---
void on_pps_signal() {
    pps_detected = true;
}

// Détecte une trame RMC quel que soit le talker : $GPRMC, $GNRMC, $GLRMC,
// $GARMC, $BDRMC... (le filtre strict $GPRMC laissait passer sans alignement
// les récepteurs multi-constellations)
bool isRmcSentence(const char* s) {
    return s[0] == '$' && s[3] == 'R' && s[4] == 'M' && s[5] == 'C';
}

// --- LOGIQUE TIME ADDER (+1s) ---
String adjustRmc(String rmc) {
    // Trouve les virgules pour extraire Heure (1) et Date (9)
    // $GPRMC,HHMMSS.ss,A,lat,N,lon,spd,cog,DDMMYY,...
    int commas[10];
    int p = 0;
    for(int i=0; i<10; i++) {
        p = rmc.indexOf(',', p);
        if(p == -1) return rmc; 
        commas[i] = p;
        p++;
    }
    
    String sTime = rmc.substring(commas[0]+1, commas[1]);
    String sDate = rmc.substring(commas[8]+1, commas[9]);
    if (sTime.length() < 6 || sDate.length() < 6) return rmc;

    long t = sTime.substring(0, 6).toInt();
    long d = sDate.toInt();
    int h=t/10000, m=(t%10000)/100, s=t%100;
    int D=d/10000, M=(d%10000)/100, Y=d%100;

    // Ajout 1 seconde
    if (++s >= 60) { s=0; m++; }
    if (m >= 60) { m=0; h++; }
    if (h >= 24) { 
        h=0; D++;
        int dim = 31;
        if(M==4||M==6||M==9||M==11) dim=30;
        if(M==2) {
            // Règle complète (siècles non bissextiles : 2100, 2200...)
            int year = 2000 + Y;
            dim = (year % 4 == 0 && (year % 100 != 0 || year % 400 == 0)) ? 29 : 28;
        }
        if(D > dim) { D=1; M++; }
        if(M > 12) { M=1; Y++; }
    }

    char buf[10];
    sprintf(buf, "%02d%02d%02d", h, m, s);
    String newTime = String(buf) + sTime.substring(6); // Garde .ss
    sprintf(buf, "%02d%02d%02d", D, M, Y);
    String newDate = String(buf);

    // Reconstruction corps (entre $ et *) en conservant le talker d'origine
    int starIndex = rmc.indexOf('*');
    String body = rmc.substring(1, commas[0]) + "," + newTime + rmc.substring(commas[1], commas[8]+1) + newDate + rmc.substring(commas[9], starIndex);
    
    // Checksum
    int sum = 0;
    for(unsigned int i=0; i<body.length(); i++) sum ^= body[i];
    String hex = String(sum, HEX);
    hex.toUpperCase();
    if (hex.length() < 2) hex = "0" + hex;
    
    return "$" + body + "*" + hex + "\r\n";
}

void flushPendingRmc() {
    if (lastRmc.length() > 0) {
        GpsUSB.print(lastRmc);
        lastRmc = "";
    }
}

void setup() {
    // Les descripteurs USB sont figés par TinyUSB_Device_Init(), appelé par le core
    // AVANT setup(), et clearConfiguration() y remet le numéro de série à null
    // (sinon la lib publie l'ID de la flash). On force donc une nouvelle
    // énumération avec le bon numéro de série : déconnexion USB, publication,
    // reconnexion — le host relit alors tous les descripteurs.
    USBDevice.detach();
    USBDevice.setSerialDescriptor(USB_SERIAL_NUMBER);
    USBDevice.attach();

    // Initialisation du port USB
    GpsUSB.begin(115200);
    
    // Initialisation du GPS sur le port série matériel (UART0)
    Serial1.begin(9600);
    
    // Init PPS
    pinMode(PPS_PIN, INPUT);
    attachInterrupt(digitalPinToInterrupt(PPS_PIN), on_pps_signal, RISING);

    // Message de démarrage
    if (GpsUSB) GpsUSB.println("RP2040 Stratum 0 v" + String(FW_VERSION) + " : Mode PPS Aligned (+1s fix)");
}

void loop() {
    // 1. Lecture et Buffering du GPS
    while (Serial1.available()) {
        char c = (char)Serial1.read();
        if (c == '\r') continue;
        if (c != '\n') {
            if (bufLen < sizeof(inputBuffer) - 1) {
                inputBuffer[bufLen++] = c;
            }
            continue;
        }

        // Fin de ligne détectée
        inputBuffer[bufLen] = '\0';
        bufLen = 0;

        if (isRmcSentence(inputBuffer)) {
            // Si un front PPS est en attente, on envoie d'abord la trame
            // précédente : elle appartient au PPS déjà détecté. Sinon, si la
            // boucle a été bloquée pendant le front, la nouvelle trame
            // écraserait l'ancienne et partirait une seconde trop tôt.
            if (pps_detected) {
                flushPendingRmc();
            }
            // On stocke la trame RMC pour la synchroniser avec le PPS
            // On ajoute 1s pour compenser le fait qu'elle sera envoyée au PROCHAIN PPS
            lastRmc = adjustRmc(String(inputBuffer));
            lastRmcTime = millis();
        } else {
            // Les autres trames passent tout de suite
            GpsUSB.print(inputBuffer);
            GpsUSB.print("\r\n");
        }
    }

    // 2. Gestion du PPS (Synchronisation)
    if (pps_detected) {
        pps_detected = false;
        // Envoi de la trame RMC stockée (si disponible)
        flushPendingRmc();
    }

    // 3. Filet de sécurité : sans front PPS (fil défectueux), la trame RMC
    // serait retenue indéfiniment et le PC ne recevrait plus aucune heure.
    // On l'envoie brute après 1,5 s sans PPS (dérive de l'alignement possible,
    // mais le flux d'heure reste vivant et la panne est visible).
    if (lastRmc.length() > 0 && (millis() - lastRmcTime) > 1500) {
        flushPendingRmc();
    }
}
