// USB-to-Bluetooth gamepad. The PC sends "R" + 14 hex digits (one 7-byte report) per line
// and this board presents it to a BlueRetro as a normal BLE gamepad.
#include <Arduino.h>
#include <NimBLEDevice.h>
#include <NimBLEHIDDevice.h>
#include <Update.h>

static const char kVersion[] = "8";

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
    // Generic PID rumble output report. BlueRetro recognises the two Magnitude usages
    // and writes large/low-frequency then small/high-frequency motor values.
    0x05,0x0F, 0x09,0x92, 0xA1,0x02, 0x85,0x02,
    0x09,0x70, 0x09,0x70,
    0x15,0x00, 0x26,0xFF,0x00, 0x75,0x08, 0x95,0x02, 0x91,0x02,
    0xC0,
    0xC0};
static const uint8_t kNeutral[7] = {128, 128, 128, 128, 0, 0, 0};

// The PC sends sticks, hat, buttons; the Bluetooth report has the hat first.
static bool send(NimBLECharacteristic *c, const uint8_t *r, bool notify = true) {
    uint8_t b[7] = {r[4], r[0], r[1], r[2], r[3], r[5], r[6]};
    c->setValue(b, 7);
    return notify && c->notify();
}

static NimBLECharacteristic *input;
static NimBLECharacteristic *output;
static volatile uint16_t linkHandle = 0xFFFF;
static volatile uint32_t linkAt = 0;
static uint8_t want[7], sent[7];
static volatile bool connected = false, subscribed = false;
static volatile uint32_t subscribedAt = 0;
static uint32_t lastLine = 0;
static int neutralLeft = 0;
static volatile bool dropLink = false;
static volatile uint32_t advertised = 0;
static volatile bool spare = true;  // which address was used last; the first try uses the real one
static volatile bool spareUsed = true;  // BlueRetro has tried the spare address, so make a new one
static uint8_t ourKeys, theirKeys;

struct ServerCb : NimBLEServerCallbacks {
    void onConnect(NimBLEServer *, NimBLEConnInfo &i) override {
        linkHandle = i.getConnHandle();
        linkAt = millis();
        if (spare) spareUsed = true;
        dropLink = false;
        connected = true;
        Serial.printf("I link up %s\n", i.getAddress().toString().c_str());
    }
    void onDisconnect(NimBLEServer *, NimBLEConnInfo &, int reason) override {
        Serial.printf("I link down %d\n", reason);
        if (subscribed) spare = true;  // it worked, so use the real address again
        connected = subscribed = false;
        advertised = 0;  // loop() starts again
    }
    void onAuthenticationComplete(NimBLEConnInfo &i) override {
        Serial.printf("I paired encrypted=%d bonded=%d\n", i.isEncrypted(), i.isBonded());
        // BlueRetro stays connected after a failed pairing and does nothing more, so start over.
        if (!i.isEncrypted()) dropLink = true;
    }
    void onConnParamsUpdate(NimBLEConnInfo &i) override {
        Serial.printf("I link interval %u us\n", i.getConnInterval() * 1250u);
    }
} serverCb;

struct InputCb : NimBLECharacteristicCallbacks {
    void onSubscribe(NimBLECharacteristic *, NimBLEConnInfo &, uint16_t v) override {
        subscribedAt = linkAt = millis();
        neutralLeft = 5;
        subscribed = v != 0;
        Serial.printf("I subscribed %u\n", v);
    }
} inputCb;

struct OutputCb : NimBLECharacteristicCallbacks {
    void onWrite(NimBLECharacteristic *c, NimBLEConnInfo &) override {
        auto value = c->getValue();
        if (value.length() >= 2) {
            // F + large/low-frequency motor + small/high-frequency motor.
            Serial.printf("F%02X%02X\n", (uint8_t)value[0], (uint8_t)value[1]);
        }
    }
} outputCb;

// Turns on rumble for BlueRetro's first output. BlueRetro starts with Accessories set to None and
// then ignores the console's rumble. It answers its web config's requests on this link too, at
// fixed handles. The setting is two bytes: mode, accessories.
// Only do this when asked: BlueRetro v1.7.3 does not answer here, and NimBLE drops the link after
// 30 seconds without an answer.
static const uint16_t kOutputSelect = 0x0044, kOutputConfig = 0x0046;
static const uint8_t kAccessoryRumble = 2;
static volatile bool accessoryBusy = false;
static bool accessoryWritten;

static int accessoryDone(int error) {
    accessoryBusy = false;
    if (error) Serial.printf("A FAILED %d\n", error);
    else Serial.println(accessoryWritten ? "A ON" : "A ALREADY");
    return 0;
}
static int accessoryRead(uint16_t conn, const ble_gatt_error *e, ble_gatt_attr *attr, void *);
static int accessorySelected(uint16_t conn, const ble_gatt_error *e, ble_gatt_attr *, void *) {
    int rc = e->status ? e->status : ble_gattc_read(conn, kOutputConfig, accessoryRead, nullptr);
    return rc ? accessoryDone(rc) : 0;
}
static int accessoryRead(uint16_t conn, const ble_gatt_error *e, ble_gatt_attr *attr, void *) {
    uint8_t config[2];
    if (e->status) return accessoryDone(e->status);
    if (OS_MBUF_PKTLEN(attr->om) != 2 || os_mbuf_copydata(attr->om, 0, 2, config)) return accessoryDone(-1);
    if (config[1] == kAccessoryRumble) return accessoryDone(0);
    if (accessoryWritten) return accessoryDone(-2);  // it did not keep the setting
    accessoryWritten = true;
    config[1] = kAccessoryRumble;  // keep the mode
    // Then read it back.
    int rc = ble_gattc_write_flat(conn, kOutputConfig, config, 2, accessorySelected, nullptr);
    return rc ? accessoryDone(rc) : 0;
}
static void enableRumble() {
    if (!subscribed || neutralLeft > 0) {
        Serial.println("A FAILED not connected");
        return;
    }
    Serial.println("A WAIT");
    if (accessoryBusy) return;
    accessoryBusy = true;
    accessoryWritten = false;
    static const uint8_t first[2] = {0, 0};
    int rc = ble_gattc_write_flat(linkHandle, kOutputSelect, first, 2, accessorySelected, nullptr);
    if (rc) accessoryDone(rc);
}

// BlueRetro allows 7.5 to 15 ms between transfers. Ask for 7.5, so buttons and rumble wait less.
// If it says no, the link stays as it was.
static void askFasterLink() {
    NimBLEServer *server = NimBLEDevice::getServer();
    uint16_t interval = server->getPeerInfoByHandle(linkHandle).getConnInterval();
    Serial.printf("I link interval %u us\n", interval * 1250u);
    if (interval > 6) server->updateConnParams(linkHandle, 6, 6, 0, 300);
}

static int hexDigit(char c) {
    if (c >= '0' && c <= '9') return c - '0';
    c |= 0x20;
    return c >= 'a' && c <= 'f' ? c - 'a' + 10 : -1;
}
// Firmware update over USB: "U <size> <md5>", then 1 KB blocks, each answered with "K".
static void update(const char *s) {
    unsigned size = 0;
    char md5[33] = "";
    static uint8_t block[1024];
    if (sscanf(s, "U %u %32s", &size, md5) != 2 || !Update.begin(size) || !Update.setMD5(md5)) {
        Serial.println("U FAILED start");
        return;
    }
    NimBLEDevice::getAdvertising()->stop();
    if (connected) NimBLEDevice::getServer()->disconnect(linkHandle);
    delay(300);
    Serial.setTimeout(5000);
    Serial.println("U READY");
    for (unsigned done = 0; done < size;) {
        size_t n = min(size - done, (unsigned)sizeof block);
        if (Serial.readBytes(block, n) != n || Update.write(block, n) != n) break;
        done += n;
        Serial.println("K");
    }
    if (Update.end()) Serial.println("U DONE");
    else Serial.printf("U FAILED %s\n", Update.errorString());
    Serial.flush();
    ESP.restart();
}

// Normally the board uses its own address and saves the pairing, like any controller.
// A BlueRetro set to manual pairing only accepts saved controllers.
// After a failed pairing BlueRetro can ignore that address until it restarts, so the board
// also tries a spare address now and then. It keeps that one until BlueRetro has tried it,
// because BlueRetro can wait forever for an address that went away. It saves nothing for those, because BlueRetro
// only has room for 16 controllers.
static void advertise() {
    NimBLEAdvertising *adv = NimBLEDevice::getAdvertising();
    adv->stop();
    if (connected) return;
    spare = !spare;
    bool ok = true;
    if (spare && spareUsed) {
        uint8_t a[6];
        esp_fill_random(a, sizeof a);
        a[5] |= 0xC0;  // static random address
        ok = NimBLEDevice::setOwnAddr(a);
        spareUsed = !ok;
    }
    NimBLEDevice::setSecurityAuth(!spare, false, false);  // BlueRetro pairs without MITM or SC
    ble_hs_cfg.sm_our_key_dist = spare ? 0 : ourKeys;
    ble_hs_cfg.sm_their_key_dist = spare ? 0 : theirKeys;
    ok = NimBLEDevice::setOwnAddrType(spare ? BLE_OWN_ADDR_RANDOM : BLE_OWN_ADDR_PUBLIC) && ok && adv->start();
    advertised = millis() | 1;
    Serial.printf("I waiting with %s address%s\n", spare ? "a spare" : "its own", ok ? "" : " FAILED");
}

static void handleLine(const char *s, int n) {
    if (n == 1 && s[0] == 'V') {
        Serial.printf("V %s\n", kVersion);
        return;
    }
    if (n == 1 && s[0] == 'A') {
        enableRumble();
        return;
    }
    if (s[0] == 'U') {
        update(s);
        return;
    }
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
    Serial.setRxBufferSize(4096);
    Serial.begin(115200);
    memcpy(want, kNeutral, 7);
    memcpy(sent, kNeutral, 7);
    NimBLEDevice::init("cAIntroller");
    ourKeys = ble_hs_cfg.sm_our_key_dist;
    theirKeys = ble_hs_cfg.sm_their_key_dist;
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
    output = hid->getOutputReport(2);
    if (output) output->setCallbacks(&outputCb);
    send(input, kNeutral, false);
    hid->startServices();
    NimBLEAdvertising *adv = NimBLEDevice::getAdvertising();
    adv->setAppearance(0x03C4);  // gamepad
    adv->addServiceUUID(hid->getHidService()->getUUID());
    // An idle BlueRetro listens for about 11 ms every 640 ms, so advertise often.
    adv->setMinInterval(0x20);  // 20 ms
    adv->setMaxInterval(0x30);  // 30 ms
    Serial.printf("I ready, firmware %s\n", kVersion);
}

void loop() {
    static char line[64];
    static int n = 0;
    static uint32_t sentAt = 0;
    while (Serial.available()) {
        char c = Serial.read();
        if (c == '\n' || c == '\r') { line[n] = 0; if (n) handleLine(line, n); n = 0; }
        else if (n < (int)sizeof line - 1) line[n++] = c;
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
            if (--neutralLeft == 0) {
                Serial.println("S CONNECTED");
                askFasterLink();
            }
        }
    } else if (subscribed && memcmp(want, sent, 7) && millis() - sentAt >= 8) {
        // No faster than the link, or old reports would queue up in front of new ones.
        if (send(input, want)) {
            memcpy(sent, want, 7);
            sentAt = millis();
        }
    }
    // Start over if pairing fails or stalls.
    if (connected && !subscribed && (dropLink || millis() - linkAt > 10000)) {
        dropLink = false;
        linkAt = millis();
        Serial.println("I pairing did not finish, trying again");
        NimBLEDevice::getServer()->disconnect(linkHandle);
    }
    if (!connected && (!advertised || millis() - advertised > (spare ? 5000 : 25000))) advertise();
    delay(1);
}
