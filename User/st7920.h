/********************************************************************
 * st7920.h - Driver GLCD 128x64 ST7920 en modo serie (PSB = GND)
 * Placa YD-CH32V307VCT6 - librería estándar WCH
 *
 * Conexión (módulo de 20 pines):
 *   1 VSS  -> GND             11..14 DB4..DB7 -> sin conectar
 *   2 VDD  -> 5V              15 PSB  -> GND  (modo serie)
 *   3 V0   -> (pote contraste) 16 NC
 *   4 RS   -> PB12 (CS)       17 RST  -> PB14
 *   5 R/W  -> PB15 (SID)      18 VOUT -> (pote contraste)
 *   6 E    -> PB13 (SCLK)     19 BLA  -> 5V   (backlight +)
 *   7..10 DB0..DB3 -> NC      20 BLK  -> GND  (backlight -)
 ********************************************************************/
#ifndef __ST7920_H
#define __ST7920_H

#include "ch32v30x.h"

/* ---- Pines (cambiar aquí si usás otros) ---- */
#define LCD_PORT        GPIOB
#define LCD_RCC         RCC_APB2Periph_GPIOB
#define LCD_CS          GPIO_Pin_12   /* RS  */
#define LCD_SCLK        GPIO_Pin_13   /* E   */
#define LCD_RST         GPIO_Pin_14   /* RST */
#define LCD_SID         GPIO_Pin_15   /* R/W */

/* Retardo de medio período de reloj (subir si la pantalla muestra basura) */
#define LCD_CLK_DLY     20

#define LCD_W           128
#define LCD_H           64

typedef enum { PX_OFF = 0, PX_ON = 1, PX_XOR = 2 } PxMode_t;

/* ---- Básico ---- */
void ST7920_Init(void);

/* ---- Modo texto (fuente interna 8x16: 4 filas x 16 caracteres) ---- */
void ST7920_TextMode(void);
void ST7920_TextClear(void);
void ST7920_TextPrint(uint8_t fila, uint8_t col, const char *s);  /* fila 0..3, col 0..15 (par) */

/* ---- Modo gráfico (búfer de 1 KB en RAM) ---- */
void ST7920_GraphicMode(void);
void ST7920_Clear(void);                         /* limpia el búfer          */
void ST7920_Update(void);                        /* envía el búfer al LCD    */
void ST7920_Pixel(int16_t x, int16_t y, PxMode_t m);
void ST7920_Line(int16_t x0, int16_t y0, int16_t x1, int16_t y1, PxMode_t m);
void ST7920_HLine(int16_t x, int16_t y, int16_t w, PxMode_t m);
void ST7920_VLine(int16_t x, int16_t y, int16_t h, PxMode_t m);
void ST7920_Rect(int16_t x, int16_t y, int16_t w, int16_t h, PxMode_t m);
void ST7920_FillRect(int16_t x, int16_t y, int16_t w, int16_t h, PxMode_t m);
void ST7920_Circle(int16_t xc, int16_t yc, int16_t r, PxMode_t m);
void ST7920_FillCircle(int16_t xc, int16_t yc, int16_t r, PxMode_t m);
void ST7920_Char(int16_t x, int16_t y, char c, uint8_t esc, PxMode_t m);       /* fuente 5x7, escala 1..4 */
void ST7920_Print(int16_t x, int16_t y, const char *s, uint8_t esc, PxMode_t m);
void ST7920_Bitmap(int16_t x, int16_t y, const uint8_t *bmp, uint8_t w, uint8_t h); /* 1 bpp, filas, MSB izq */
void ST7920_Invert(void);                        /* invierte todo el búfer   */
uint8_t *ST7920_Buffer(void);                    /* búfer 64 x 16 bytes      */

#endif /* __ST7920_H */
