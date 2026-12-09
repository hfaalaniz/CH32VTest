/********************************************************************
 * st7920.c - Driver GLCD 128x64 ST7920 en modo serie (bit-bang)
 ********************************************************************/
#include "st7920.h"
#include "debug.h"   /* Delay_Ms(), Delay_Us() */
#include <stdlib.h>

/* Búfer de pantalla: 64 filas x 16 bytes, bit7 = píxel de la izquierda */
static uint8_t fb[LCD_H][LCD_W / 8];

/* ------------------------------------------------------------------ */
/* Nivel bajo                                                          */
/* ------------------------------------------------------------------ */
#define PIN_H(p)  (LCD_PORT->BSHR = (p))
#define PIN_L(p)  (LCD_PORT->BCR  = (p))

static inline void clk_dly(void)
{
    for (volatile uint16_t i = 0; i < LCD_CLK_DLY; i++) __asm__("nop");
}

static void spi_byte(uint8_t b)
{
    for (uint8_t i = 0; i < 8; i++) {
        (b & 0x80) ? PIN_H(LCD_SID) : PIN_L(LCD_SID);
        clk_dly();
        PIN_H(LCD_SCLK);
        clk_dly();
        PIN_L(LCD_SCLK);
        b <<= 1;
    }
}

/* rs = 0 comando, rs = 1 dato */
static void lcd_write(uint8_t rs, uint8_t v)
{
    PIN_H(LCD_CS);
    spi_byte(rs ? 0xFA : 0xF8);      /* sincronismo: 11111 RW RS 0 */
    spi_byte(v & 0xF0);              /* nibble alto */
    spi_byte((uint8_t)(v << 4));     /* nibble bajo */
    PIN_L(LCD_CS);
    Delay_Us(80);                    /* tiempo de ejecución típico 72 us */
}

static inline void cmd(uint8_t c)  { lcd_write(0, c); }
static inline void dat(uint8_t d)  { lcd_write(1, d); }

/* ------------------------------------------------------------------ */
/* Inicialización                                                      */
/* ------------------------------------------------------------------ */
void ST7920_Init(void)
{
    GPIO_InitTypeDef g = {0};
    RCC_APB2PeriphClockCmd(LCD_RCC, ENABLE);
    g.GPIO_Pin   = LCD_CS | LCD_SCLK | LCD_RST | LCD_SID;
    g.GPIO_Mode  = GPIO_Mode_Out_PP;
    g.GPIO_Speed = GPIO_Speed_50MHz;
    GPIO_Init(LCD_PORT, &g);

    PIN_L(LCD_CS | LCD_SCLK | LCD_SID);

    /* Reset por hardware */
    PIN_H(LCD_RST); Delay_Ms(10);
    PIN_L(LCD_RST); Delay_Ms(10);
    PIN_H(LCD_RST); Delay_Ms(50);

    cmd(0x30); Delay_Us(150);   /* modo básico, 8 bits */
    cmd(0x30); Delay_Us(50);
    cmd(0x0C);                  /* display ON, cursor OFF */
    cmd(0x01); Delay_Ms(2);     /* borrar DDRAM */
    cmd(0x06);                  /* entry mode: incrementa */

    ST7920_GraphicMode();
    ST7920_Clear();
    ST7920_Update();
    ST7920_TextMode();
}

/* ------------------------------------------------------------------ */
/* Modo texto                                                          */
/* ------------------------------------------------------------------ */
void ST7920_TextMode(void)
{
    cmd(0x34);                  /* extendido, gráfico OFF */
    cmd(0x30);                  /* vuelve a básico */
    cmd(0x0C);
}

void ST7920_TextClear(void)
{
    cmd(0x30);
    cmd(0x01);
    Delay_Ms(2);
}

void ST7920_TextPrint(uint8_t fila, uint8_t col, const char *s)
{
    static const uint8_t base[4] = { 0x80, 0x90, 0x88, 0x98 };
    cmd(0x30);
    cmd(base[fila & 3] + (col >> 1));   /* cada dirección = 2 caracteres */
    while (*s && col < 16) { dat((uint8_t)*s++); col++; }
}

/* ------------------------------------------------------------------ */
/* Modo gráfico                                                        */
/* ------------------------------------------------------------------ */
void ST7920_GraphicMode(void)
{
    cmd(0x30);
    cmd(0x01); Delay_Ms(2);     /* limpia el texto para que no se superponga */
    cmd(0x34);                  /* extendido */
    cmd(0x36);                  /* gráfico ON */
}

void ST7920_Clear(void)
{
    uint8_t *p = &fb[0][0];
    for (uint16_t i = 0; i < sizeof(fb); i++) p[i] = 0;
}

void ST7920_Update(void)
{
    for (uint8_t y = 0; y < LCD_H; y++) {
        if (y < 32) { cmd(0x80 | y);        cmd(0x80 | 0); }
        else        { cmd(0x80 | (y - 32)); cmd(0x80 | 8); }
        for (uint8_t x = 0; x < LCD_W / 8; x++) dat(fb[y][x]);
    }
}

void ST7920_Invert(void)
{
    uint8_t *p = &fb[0][0];
    for (uint16_t i = 0; i < sizeof(fb); i++) p[i] ^= 0xFF;
}

uint8_t *ST7920_Buffer(void)
{
    return &fb[0][0];
}

void ST7920_Pixel(int16_t x, int16_t y, PxMode_t m)
{
    if (x < 0 || x >= LCD_W || y < 0 || y >= LCD_H) return;
    uint8_t mask = 0x80 >> (x & 7);
    uint8_t *b = &fb[y][x >> 3];
    if (m == PX_ON)       *b |= mask;
    else if (m == PX_OFF) *b &= (uint8_t)~mask;
    else                  *b ^= mask;
}

void ST7920_Line(int16_t x0, int16_t y0, int16_t x1, int16_t y1, PxMode_t m)
{
    int16_t dx = abs(x1 - x0), sx = x0 < x1 ? 1 : -1;
    int16_t dy = -abs(y1 - y0), sy = y0 < y1 ? 1 : -1;
    int16_t err = dx + dy;
    for (;;) {
        ST7920_Pixel(x0, y0, m);
        if (x0 == x1 && y0 == y1) break;
        int16_t e2 = 2 * err;
        if (e2 >= dy) { err += dy; x0 += sx; }
        if (e2 <= dx) { err += dx; y0 += sy; }
    }
}

void ST7920_HLine(int16_t x, int16_t y, int16_t w, PxMode_t m) { while (w-- > 0) ST7920_Pixel(x++, y, m); }
void ST7920_VLine(int16_t x, int16_t y, int16_t h, PxMode_t m) { while (h-- > 0) ST7920_Pixel(x, y++, m); }

void ST7920_Rect(int16_t x, int16_t y, int16_t w, int16_t h, PxMode_t m)
{
    ST7920_HLine(x, y, w, m);
    ST7920_HLine(x, y + h - 1, w, m);
    ST7920_VLine(x, y + 1, h - 2, m);
    ST7920_VLine(x + w - 1, y + 1, h - 2, m);
}

void ST7920_FillRect(int16_t x, int16_t y, int16_t w, int16_t h, PxMode_t m)
{
    for (int16_t j = 0; j < h; j++) ST7920_HLine(x, y + j, w, m);
}

void ST7920_Circle(int16_t xc, int16_t yc, int16_t r, PxMode_t m)
{
    int16_t x = 0, y = r, d = 1 - r;
    while (x <= y) {
        ST7920_Pixel(xc + x, yc + y, m); ST7920_Pixel(xc - x, yc + y, m);
        ST7920_Pixel(xc + x, yc - y, m); ST7920_Pixel(xc - x, yc - y, m);
        ST7920_Pixel(xc + y, yc + x, m); ST7920_Pixel(xc - y, yc + x, m);
        ST7920_Pixel(xc + y, yc - x, m); ST7920_Pixel(xc - y, yc - x, m);
        if (d < 0) d += 2 * x + 3;
        else { d += 2 * (x - y) + 5; y--; }
        x++;
    }
}

void ST7920_FillCircle(int16_t xc, int16_t yc, int16_t r, PxMode_t m)
{
    for (int16_t dy = -r; dy <= r; dy++)
        for (int16_t dx = -r; dx <= r; dx++)
            if (dx * dx + dy * dy <= r * r) ST7920_Pixel(xc + dx, yc + dy, m);
}

/* ------------------------------------------------------------------ */
/* Texto en modo gráfico: fuente 5x7 (ASCII 32..126), columnas, LSB arriba */
/* ------------------------------------------------------------------ */
static const uint8_t font5x7[][5] = {
 {0x00,0x00,0x00,0x00,0x00},{0x00,0x00,0x5F,0x00,0x00},{0x00,0x07,0x00,0x07,0x00},{0x14,0x7F,0x14,0x7F,0x14},
 {0x24,0x2A,0x7F,0x2A,0x12},{0x23,0x13,0x08,0x64,0x62},{0x36,0x49,0x55,0x22,0x50},{0x00,0x05,0x03,0x00,0x00},
 {0x00,0x1C,0x22,0x41,0x00},{0x00,0x41,0x22,0x1C,0x00},{0x08,0x2A,0x1C,0x2A,0x08},{0x08,0x08,0x3E,0x08,0x08},
 {0x00,0x50,0x30,0x00,0x00},{0x08,0x08,0x08,0x08,0x08},{0x00,0x60,0x60,0x00,0x00},{0x20,0x10,0x08,0x04,0x02},
 {0x3E,0x51,0x49,0x45,0x3E},{0x00,0x42,0x7F,0x40,0x00},{0x42,0x61,0x51,0x49,0x46},{0x21,0x41,0x45,0x4B,0x31},
 {0x18,0x14,0x12,0x7F,0x10},{0x27,0x45,0x45,0x45,0x39},{0x3C,0x4A,0x49,0x49,0x30},{0x01,0x71,0x09,0x05,0x03},
 {0x36,0x49,0x49,0x49,0x36},{0x06,0x49,0x49,0x29,0x1E},{0x00,0x36,0x36,0x00,0x00},{0x00,0x56,0x36,0x00,0x00},
 {0x08,0x14,0x22,0x41,0x00},{0x14,0x14,0x14,0x14,0x14},{0x00,0x41,0x22,0x14,0x08},{0x02,0x01,0x51,0x09,0x06},
 {0x32,0x49,0x79,0x41,0x3E},{0x7E,0x11,0x11,0x11,0x7E},{0x7F,0x49,0x49,0x49,0x36},{0x3E,0x41,0x41,0x41,0x22},
 {0x7F,0x41,0x41,0x22,0x1C},{0x7F,0x49,0x49,0x49,0x41},{0x7F,0x09,0x09,0x01,0x01},{0x3E,0x41,0x41,0x51,0x32},
 {0x7F,0x08,0x08,0x08,0x7F},{0x00,0x41,0x7F,0x41,0x00},{0x20,0x40,0x41,0x3F,0x01},{0x7F,0x08,0x14,0x22,0x41},
 {0x7F,0x40,0x40,0x40,0x40},{0x7F,0x02,0x04,0x02,0x7F},{0x7F,0x04,0x08,0x10,0x7F},{0x3E,0x41,0x41,0x41,0x3E},
 {0x7F,0x09,0x09,0x09,0x06},{0x3E,0x41,0x51,0x21,0x5E},{0x7F,0x09,0x19,0x29,0x46},{0x46,0x49,0x49,0x49,0x31},
 {0x01,0x01,0x7F,0x01,0x01},{0x3F,0x40,0x40,0x40,0x3F},{0x1F,0x20,0x40,0x20,0x1F},{0x7F,0x20,0x18,0x20,0x7F},
 {0x63,0x14,0x08,0x14,0x63},{0x03,0x04,0x78,0x04,0x03},{0x61,0x51,0x49,0x45,0x43},{0x00,0x7F,0x41,0x41,0x00},
 {0x02,0x04,0x08,0x10,0x20},{0x00,0x41,0x41,0x7F,0x00},{0x04,0x02,0x01,0x02,0x04},{0x40,0x40,0x40,0x40,0x40},
 {0x00,0x01,0x02,0x04,0x00},{0x20,0x54,0x54,0x54,0x78},{0x7F,0x48,0x44,0x44,0x38},{0x38,0x44,0x44,0x44,0x20},
 {0x38,0x44,0x44,0x48,0x7F},{0x38,0x54,0x54,0x54,0x18},{0x08,0x7E,0x09,0x01,0x02},{0x08,0x14,0x54,0x54,0x3C},
 {0x7F,0x08,0x04,0x04,0x78},{0x00,0x44,0x7D,0x40,0x00},{0x20,0x40,0x44,0x3D,0x00},{0x00,0x7F,0x10,0x28,0x44},
 {0x00,0x41,0x7F,0x40,0x00},{0x7C,0x04,0x18,0x04,0x78},{0x7C,0x08,0x04,0x04,0x78},{0x38,0x44,0x44,0x44,0x38},
 {0x7C,0x14,0x14,0x14,0x08},{0x08,0x14,0x14,0x18,0x7C},{0x7C,0x08,0x04,0x04,0x08},{0x48,0x54,0x54,0x54,0x20},
 {0x04,0x3F,0x44,0x40,0x20},{0x3C,0x40,0x40,0x20,0x7C},{0x1C,0x20,0x40,0x20,0x1C},{0x3C,0x40,0x30,0x40,0x3C},
 {0x44,0x28,0x10,0x28,0x44},{0x0C,0x50,0x50,0x50,0x3C},{0x44,0x64,0x54,0x4C,0x44},{0x00,0x08,0x36,0x41,0x00},
 {0x00,0x00,0x7F,0x00,0x00},{0x00,0x41,0x36,0x08,0x00},{0x08,0x04,0x08,0x10,0x08}
};

void ST7920_Char(int16_t x, int16_t y, char c, uint8_t esc, PxMode_t m)
{
    if (c < 32 || c > 126) c = '?';
    if (esc == 0) esc = 1;
    const uint8_t *g = font5x7[c - 32];
    for (uint8_t col = 0; col < 5; col++)
        for (uint8_t row = 0; row < 7; row++)
            if (g[col] & (1 << row)) {
                if (esc == 1) ST7920_Pixel(x + col, y + row, m);
                else ST7920_FillRect(x + col * esc, y + row * esc, esc, esc, m);
            }
}

void ST7920_Print(int16_t x, int16_t y, const char *s, uint8_t esc, PxMode_t m)
{
    if (esc == 0) esc = 1;
    while (*s) { ST7920_Char(x, y, *s++, esc, m); x += 6 * esc; }
}

void ST7920_Bitmap(int16_t x, int16_t y, const uint8_t *bmp, uint8_t w, uint8_t h)
{
    uint8_t bpr = (uint8_t)((w + 7) / 8);
    for (uint8_t j = 0; j < h; j++)
        for (uint8_t i = 0; i < w; i++)
            ST7920_Pixel(x + i, y + j, (bmp[j * bpr + (i >> 3)] & (0x80 >> (i & 7))) ? PX_ON : PX_OFF);
}
