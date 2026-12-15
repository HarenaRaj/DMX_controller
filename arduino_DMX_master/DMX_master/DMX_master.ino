/*
 * DMX master : reçoit l'univers DMX envoyé par HLight sur le port série USB
 * et le transmet sur le bus DMX avec DMXSerial.
 *
 * Trame binaire envoyée par HLight (Services/DmxSender.cs) :
 *   0x7E | début (2 octets, LSB d'abord) | longueur (2 octets, LSB d'abord) | données
 *        | somme de contrôle (2 octets) | 0xE7
 * 'début' est l'index 0-based du premier canal (canal DMX = début + 1), longueur de 1 à 512.
 * Somme de contrôle : Fletcher-16 (somme1 puis somme2, modulo 255) de l'en-tête et des données.
 * Une trame n'est appliquée que si l'en-tête est valide, la somme de contrôle juste et l'octet
 * de fin correct : une trame tronquée ou mal alignée n'arrive jamais sur les projecteurs.
 * À téléverser avec la version de HLight qui envoie la somme de contrôle (sinon presque
 * toutes les trames sont rejetées).
 * HLight n'envoie que les canaux modifiés : DMXSerial continue de rafraîchir le bus
 * avec les dernières valeurs reçues.
 *
 * Carte : DMXSerial occupe un UART matériel.
 *  - ATmega32U4 (Leonardo, Micro, Pro Micro) : DMXSerial utilise Serial1, Serial (USB) reste libre.
 *  - Mega : modifier DMXSerial_avr.h pour utiliser le port 1 (DMX_USE_PORT1).
 *  - Uno / Nano (ATmega328P) : un seul UART partagé avec l'USB, ce montage est impossible.
 */
#include <DMXSerial.h>

#if defined(__AVR_ATmega328P__) || defined(__AVR_ATmega168__)
#error "Sur cette carte, DMXSerial et Serial (USB) partagent le meme UART : utiliser un Leonardo / Micro (ATmega32U4)."
#endif

const uint8_t  FRAME_START = 0x7E;
const uint8_t  FRAME_END   = 0xE7;
const uint16_t DMX_CHANNELS = 512;
const unsigned long FRAME_TIMEOUT_MS = 100;  // trame incomplète abandonnée après ce délai

enum RxState : uint8_t { WAIT_START, READ_HEADER, READ_DATA, READ_CHECK, READ_END };

uint8_t  frameData[DMX_CHANNELS];
uint8_t  header[4];
uint8_t  headerIndex = 0;
uint16_t frameStart = 0;
uint16_t frameLength = 0;
uint16_t dataIndex = 0;
uint8_t  sum1 = 0, sum2 = 0;     // Fletcher-16 calculé au fil des octets
uint8_t  check[2];
uint8_t  checkIndex = 0;
RxState  state = WAIT_START;
unsigned long lastByteTime = 0;

// Fletcher-16 : sommes modulo 255
inline void addToChecksum(uint8_t b) {
  uint16_t s = sum1 + b;
  if (s >= 255) s -= 255;
  sum1 = s;
  s = sum2 + sum1;
  if (s >= 255) s -= 255;
  sum2 = s;
}

void setup() {
  DMXSerial.init(DMXController); // Initialisation DMX
  // Les 512 canaux sont émis sur le bus dès le départ (lyres patchées à 352 et au-delà),
  // sans dépendre du premier univers complet envoyé par HLight
  DMXSerial.maxChannel(DMX_CHANNELS);
  Serial.begin(250000);          // Communication série avec HLight
}

void loop() {
  // Trame tronquée (octets perdus, timeout côté PC...) : on se resynchronise sur la suivante
  if (state != WAIT_START && millis() - lastByteTime > FRAME_TIMEOUT_MS) {
    state = WAIT_START;
  }

  while (Serial.available() > 0) {
    uint8_t b = Serial.read();
    lastByteTime = millis();

    switch (state) {
      case WAIT_START:
        if (b == FRAME_START) {
          headerIndex = 0;
          sum1 = 0;
          sum2 = 0;
          state = READ_HEADER;
        }
        break;

      case READ_HEADER:
        addToChecksum(b);
        header[headerIndex++] = b;
        if (headerIndex == sizeof(header)) {
          frameStart  = header[0] | ((uint16_t)header[1] << 8);
          frameLength = header[2] | ((uint16_t)header[3] << 8);
          if (frameLength == 0 || frameStart >= DMX_CHANNELS || frameLength > DMX_CHANNELS - frameStart) {
            state = WAIT_START;  // en-tête invalide
          } else {
            dataIndex = 0;
            state = READ_DATA;
          }
        }
        break;

      case READ_DATA:
        addToChecksum(b);
        frameData[dataIndex++] = b;
        if (dataIndex == frameLength) {
          checkIndex = 0;
          state = READ_CHECK;
        }
        break;

      case READ_CHECK:
        check[checkIndex++] = b;
        if (checkIndex == sizeof(check)) state = READ_END;
        break;

      case READ_END:
        // Trame appliquée seulement si tout concorde ; sinon on attend le début de la suivante
        if (b == FRAME_END && check[0] == sum1 && check[1] == sum2) applyFrame();
        state = WAIT_START;
        break;
    }
  }
}

// Copie la trame validée dans le buffer DMX (canaux DMX numérotés à partir de 1)
void applyFrame() {
  for (uint16_t i = 0; i < frameLength; i++) {
    DMXSerial.write(frameStart + i + 1, frameData[i]);
  }
}
