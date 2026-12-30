#include <SPI.h>
#include <Adafruit_GFX.h>
#include <Adafruit_ILI9341.h>
#include <math.h>
#include <stdio.h>
#include <string.h>

// Mismos pines que el sketch original.
#define TFT_CS   14
#define TFT_DC   27
#define TFT_RST  26
#define TOUCH_CS 25

Adafruit_ILI9341 tft(TFT_CS, TFT_DC, TFT_RST);

constexpr uint16_t BG = 0x0841, PANEL = 0x10A3, CYAN = 0x07FF;
constexpr uint16_t ORANGE = 0xFD20, GREEN = 0x07E0, WHITE = 0xFFFF;
constexpr uint16_t GREY = 0x8410, RED = 0xF800;

struct TextField {
  int x, y, width, size;
  uint16_t foreground, background;
  char previous[32] = "";

  TextField(int left, int top, int chars, int textSize, uint16_t fg, uint16_t bg)
    : x(left), y(top), width(chars), size(textSize), foreground(fg), background(bg) {}

  void update(const char* text) {
    // Rellenar el campo evita que queden restos al acortarse el texto.
    char padded[32];
    int n = constrain(width, 1, (int)sizeof(padded) - 1);
    int len = min((int)strlen(text), n);
    memcpy(padded, text, len);
    memset(padded + len, ' ', n - len);
    padded[n] = '\0';
    if (strcmp(previous, padded) == 0) return;
    strcpy(previous, padded);
    tft.setTextSize(size);
    tft.setTextColor(foreground, background);
    tft.setCursor(x, y);
    tft.print(padded);
  }
};

struct Bar {
  int x, y, width;
  uint16_t color;
  int previous = 0;

  Bar(int left, int top, int barWidth, uint16_t barColor)
    : x(left), y(top), width(barWidth), color(barColor) {}

  void init() {
    tft.fillRoundRect(x, y, width, 7, 3, GREY);
    previous = 0;
  }

  void update(float percent) {
    // Solo se pinta la franja cuyo ancho ha cambiado.
    int next = percent < 0 ? 0 : constrain((int)((width - 2) * percent / 100.0f + 0.5f), 0, width - 2);
    if (next > previous)
      tft.fillRect(x + 1 + previous, y + 1, next - previous, 5, color);
    else if (next < previous)
      tft.fillRect(x + 1 + next, y + 1, previous - next, 5, GREY);
    previous = next;
  }
};

struct Card {
  int x, y;
  const char* title;
  uint16_t color;
  TextField loadText, tempText, clockText;
  Bar bar;

  Card(int left, int top, const char* name, uint16_t accent)
    : x(left), y(top), title(name), color(accent),
      loadText{left + 9, top + 24, 4, 2, WHITE, PANEL},
      tempText{left + 9, top + 62, 8, 1, WHITE, PANEL},
      clockText{left + 77, top + 62, 8, 1, WHITE, PANEL},
      bar{left + 9, top + 47, 132, accent} {}

  void init() {
    tft.fillRoundRect(x, y, 150, 88, 7, PANEL);
    tft.setTextSize(1);
    tft.setTextColor(color, PANEL);
    tft.setCursor(x + 9, y + 8);
    tft.print(title);
    bar.init();
    update(-1, -999, -1);
  }

  void update(float load, float temp, float mhz) {
    char text[24];
    if (load >= 0) snprintf(text, sizeof(text), "%.0f%%", load);
    else strcpy(text, "--%");
    loadText.update(text);
    bar.update(load);
    if (temp >= -50) snprintf(text, sizeof(text), "T:%.0f C", temp);
    else strcpy(text, "T:-- C");
    tempText.update(text);
    if (mhz >= 0) snprintf(text, sizeof(text), "F:%.2fG", mhz / 1000.0f);
    else strcpy(text, "F:--");
    clockText.update(text);
  }
};

Card cpu(8, 34, "CPU", CYAN);
Card gpu(162, 34, "GPU", ORANGE);
Bar ramBar{18, 162, 284, CYAN};
TextField ramAmount{210, 141, 16, 1, WHITE, PANEL};
TextField ramUsage{18, 179, 20, 1, WHITE, PANEL};
TextField statusText{239, 13, 7, 1, RED, BG};

bool dataReceived = false;
unsigned long lastUpdate = 0;

void drawStaticDashboard() {
  // Único borrado completo de la pantalla.
  tft.fillScreen(BG);
  tft.setTextSize(2);
  tft.setTextColor(CYAN, BG);
  tft.setCursor(9, 8);
  tft.print("MONITORIZACION");
  statusText.update("WAIT");
  cpu.init();
  gpu.init();
  tft.fillRoundRect(8, 131, 304, 65, 7, PANEL);
  tft.setTextSize(1);
  tft.setTextColor(CYAN, PANEL);
  tft.setCursor(18, 141);
  tft.print("MEMORIA DEL SISTEMA");
  ramBar.init();
  ramAmount.update("-- / -- GB");
  ramUsage.update("RAM: --%");
  tft.drawFastHLine(8, 207, 304, GREY);
  tft.setTextColor(GREY, BG);
  tft.setCursor(9, 218);
  tft.print("USB SERIAL | 1 SEC REFRESH");
}

char serialBuffer[128];
size_t bufferPosition = 0;
bool discardLine = false;

void processData(const char* line) {
  float v[9];
  int consumed = 0;
  int count = sscanf(line, "M,%f,%f,%f,%f,%f,%f,%f,%f,%f%n",
    &v[0], &v[1], &v[2], &v[3], &v[4], &v[5], &v[6], &v[7], &v[8], &consumed);
  if (count != 9 || consumed == 0 || line[consumed] != '\0') return;
  for (int i = 0; i < 9; i++) if (!isfinite(v[i])) return;
  if (v[0] < 0 || v[0] > 100 || v[3] < 0 || v[3] > 100 ||
      v[6] < 0 || v[6] > 100 || v[1] < -50 || v[1] > 150 ||
      v[4] < -50 || v[4] > 150 || v[2] < 0 || v[5] < 0 ||
      v[7] < 0 || v[8] <= 0 || v[7] > v[8]) return;

  cpu.update(v[0], v[1], v[2]);
  gpu.update(v[3], v[4], v[5]);
  char text[32];
  snprintf(text, sizeof(text), "%.1f/%.1f GB", v[7], v[8]);
  ramAmount.update(text);
  ramBar.update(v[6]);
  snprintf(text, sizeof(text), "RAM: %.0f%%", v[6]);
  ramUsage.update(text);
  if (!dataReceived) {
    statusText.foreground = GREEN;
    statusText.update("ONLINE");
  }
  dataReceived = true;
  lastUpdate = millis();
  Serial.println("OK");
}

void setup() {
  Serial.begin(115200);
  pinMode(TFT_CS, OUTPUT);
  digitalWrite(TFT_CS, HIGH);
  pinMode(TOUCH_CS, OUTPUT);
  digitalWrite(TOUCH_CS, HIGH);
  SPI.begin(18, 19, 23, -1);
  tft.begin();
  tft.setRotation(1);
  drawStaticDashboard();
  Serial.println("MONITORIZACION LISTA");
}

void loop() {
  while (Serial.available()) {
    char c = (char)Serial.read();
    if (c == '\n') {
      if (!discardLine) {
        serialBuffer[bufferPosition] = '\0';
        processData(serialBuffer);
      }
      bufferPosition = 0;
      discardLine = false;
    } else if (c != '\r' && !discardLine) {
      if (bufferPosition < sizeof(serialBuffer) - 1)
        serialBuffer[bufferPosition++] = c;
      else
        discardLine = true;
    }
  }
  if (dataReceived && millis() - lastUpdate > 5000) {
    dataReceived = false;
    statusText.foreground = RED;
    statusText.update("OFFLINE");
  }
}
