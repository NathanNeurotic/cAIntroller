// USB-to-Bluetooth gamepad. The PC sends "R" + 14 hex digits (one 7-byte report) per line
// and this board presents it to a BlueRetro as a normal BLE gamepad.
#include <Arduino.h>
#include <NimBLEDevice.h>
#include <NimBLEHIDDevice.h>

static const uint8_t kMap[] = {
    0x05,0x01, 0x09,0x05, 0xA1,0x01, 0x85,0x01,
    // The hat must stay first. BlueRetro v1.7.3 guesses the controller from the order of
    // its inputs, and sticks + hat + buttons is taken for a PS4 pad, where hat 0 means Up.
    // Hat, 1..8, 0 = released
    0x09,0x39, 0x15,0x01, 0x25,0x08, 0x35,0x00, 0x46,0x3B,0x01, 0x65,0x14,
    0x75,0x04, 0x95,0x01, 0x81,0x42,
    0x65,0x00, 0x45,0x00, 0x75,0x04, 0x95,0x01, 0x81,0x03,
    // X, Y, Z, Rz: two sticks, 8 bits each
    0x09,0x30, 0x09,0x31, 0x09,0x32, 0x09,0x35,
    0x15,0x00, 0x26,0xFF,0x00, 0x75,0x08, 0x95,0x04, 0x81,0x02,
    // 15 buttons and one padding bit
    0x05,0x09, 0x19,0x01, 0x29,0x0F, 0x15,0x00, 0x25,0x01,
    0x75,0x01, 0x95,0x0F, 0x81,0x02, 0x75,0x01, 0x95,0x01, 0x81,0x03,
    0xC0};
static const uint8_t kNeutral[7] = {128, 128, 128, 128, 0, 0, 0};

// The PC sends sticks, hat, buttons; the Bluetooth report has the hat first.
static bool send(NimBLECharacteristic *c, const uint8_t *r, bool notify = true) {
    uint8_t b[7] = {r[4], r[0], r[1], r[2], r[3], r[5], r[6]};
    c->setValue(b, 7);
    return notify && c->notify();
}

static NimBLECharacteristic *input;
static volatile uint16_t linkHandle = 0xFFFF;
static volatile uint32_t linkAt = 0;
static uint8_t want[7], sent[7];
static volatile bool connected = false, subscribed = false;
static volatile uint32_t subscribedAt = 0;
static uint32_t lastLine = 0;
static int neutralLeft = 0;

struct ServerCb : NimBLEServerCallbacks {
    void onConnect(NimBLEServer *, NimBLEConnInfo &i) override {
        linkHandle = i.getConnHandle();
        linkAt = millis();
        connected = true;
        Serial.printf("I link up %s\n", i.getAddress().toString().c_str());
    }
    void onDisconnect(NimBLEServer *, NimBLEConnInfo &, int reason) override {
        connected = subscribed = false;
        Serial.printf("I link down %d\n", reason);
        NimBLEDevice::startAdvertising();
    }
    void onAuthenticationComplete(NimBLEConnInfo &i) override {
        Serial.printf("I paired encrypted=%d bonded=%d\n", i.isEncrypted(), i.isBonded());
    }
} serverCb;

struct InputCb : NimBLECharacteristicCallbacks {
    void onSubscribe(NimBLECharacteristic *, NimBLEConnInfo &, uint16_t v) override {
        subscribedAt = millis();
        neutralLeft = 5;
        subscribed = v != 0;
        Serial.printf("I subscribed %u\n", v);
    }
} inputCb;

static int hexDigit(char c) {
    if (c >= '0' && c <= '9') return c - '0';
    c |= 0x20;
    return c >= 'a' && c <= 'f' ? c - 'a' + 10 : -1;
}
static void handleLine(const char *s, int n) {
    if (n == 1 && s[0] == '?') {
        Serial.printf("S %s\n", subscribed ? "CONNECTED" : connected ? "PAIRING" : "WAITING");
        return;
    }
    if (n != 15 || s[0] != 'R') return;
    uint8_t r[7];
    for (int i = 0; i < 7; i++) {
        int a = hexDigit(s[1 + i * 2]), b = hexDigit(s[2 + i * 2]);
        if (a < 0 || b < 0) return;
        r[i] = a << 4 | b;
    }
    memcpy(want, r, 7);
    lastLine = millis();
}

void setup() {
    Serial.begin(115200);
    memcpy(want, kNeutral, 7);
    memcpy(sent, kNeutral, 7);
    NimBLEDevice::init("PS2 Agent Pad");
    NimBLEDevice::setSecurityAuth(true, false, false);  // BlueRetro pairs without MITM or SC
    NimBLEDevice::setSecurityIOCap(BLE_HS_IO_NO_INPUT_OUTPUT);
    NimBLEServer *server = NimBLEDevice::createServer();
    server->setCallbacks(&serverCb);
    auto *hid = new NimBLEHIDDevice(server);
    hid->setReportMap((uint8_t *)kMap, sizeof kMap);
    hid->setManufacturer("DIY");
    hid->setPnp(0x02, 0x1209, 0x0001, 0x0100);
    hid->setHidInfo(0x00, 0x01);
    input = hid->getInputReport(1);
    input->setCallbacks(&inputCb);
    send(input, kNeutral, false);
    hid->startServices();
    NimBLEAdvertising *adv = NimBLEDevice::getAdvertising();
    adv->setAppearance(0x03C4);  // gamepad
    adv->addServiceUUID(hid->getHidService()->getUUID());
    adv->start();
    Serial.printf("I ready %s\n", NimBLEDevice::getAddress().toString().c_str());
}

void loop() {
    static char line[24];
    static int n = 0;
    while (Serial.available()) {
        char c = Serial.read();
        if (c == '\n' || c == '\r') { if (n) handleLine(line, n); n = 0; }
        else if (n < (int)sizeof line) line[n++] = c;
        else n = 0;
    }
    // Let go of everything if the PC stops talking.
    if (millis() - lastLine > 500) memcpy(want, kNeutral, 7);

    if (subscribed && neutralLeft > 0) {
        // The first report sets BlueRetro's stick centre, so it must be neutral.
        if (millis() - subscribedAt > 1000) {
            send(input, kNeutral);
            memcpy(sent, kNeutral, 7);
            subscribedAt = millis() - 900;
            if (--neutralLeft == 0) Serial.println("S CONNECTED");
        }
    } else if (subscribed && memcmp(want, sent, 7)) {
        if (send(input, want)) memcpy(sent, want, 7);
        delay(8);
    }
    // Start over if pairing stalls.
    if (connected && !subscribed && millis() - linkAt > 15000) {
        linkAt = millis();
        Serial.println("I pairing stalled, reconnecting");
        NimBLEDevice::getServer()->disconnect(linkHandle);
    }
    delay(1);
}
