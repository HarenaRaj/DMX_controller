/*
 * DMX master : reçoit l'univers DMX envoyé par HLight sur le port série USB
 * et le transmet sur le bus DMX avec DMXSerial.
 *
 * Trame binaire envoyée par HLight (Services/DmxSender.cs) :
 *   0x7E | début (2 octets, LSB d'abord) | longueur (2 octets, LSB d'abord) | données | 0xE7
 * 'début' est l'index 0-based du premier canal (canal DMX = début + 1), longueur de 1 à 512.
 * Une trame n'est appliquée que si l'en-tête est valide et l'octet de fin correct.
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

enum RxState : uint8_t { WAIT_START, READ_HEADER, READ_DATA, READ_END };

uint8_t  frameData[DMX_CHANNELS];
uint8_t  header[4];
uint8_t  headerIndex = 0;
uint16_t frameStart = 0;
uint16_t frameLength = 0;
uint16_t dataIndex = 0;
RxState  state = WAIT_START;
unsigned long lastByteTime = 0;

void setup() {
  DMXSerial.init(DMXController); // Initialisation DMX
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
          state = READ_HEADER;
        }
        break;

      case READ_HEADER:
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
        frameData[dataIndex++] = b;
        if (dataIndex == frameLength) state = READ_END;
        break;

      case READ_END:
        if (b == FRAME_END) applyFrame();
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
