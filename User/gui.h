/********************************************************************
 * gui.h - Motor de pantallas GLCD (paquetes generados por GlcdDesigner)
 *
 * Interpreta el paquete binario descrito en Designer/FORMATO.md.
 * El mismo paquete puede venir de:
 *   - GUI_PACK[] compilado (gui_pack.c exportado por el diseñador)
 *   - RAM, recibido por USART1 (gui_proto.c)
 *   - Flash W25Q32 (gui_flash.c)
 ********************************************************************/
#ifndef __GUI_H
#define __GUI_H

#include <stdint.h>

/* ---- Límites (deben coincidir con PackWriter en el diseñador) ---- */
#define GUI_MAX_VARS        32      /* variables numéricas            */
#define GUI_MAX_STRS        8       /* variables de texto             */
#define GUI_STR_LEN         22      /* 21 caracteres + '\0'           */
#define GUI_MAX_CHARTS      4       /* variables con historial        */
#define GUI_CHART_LEN       126     /* muestras por gráfico           */
#define GUI_PACK_MAX        16384   /* búfer RAM para paquetes        */
#define GUI_MIN_REFRESH_MS  120     /* ~100 ms tarda un refresco      */

/* Códigos de estado (mismos que el protocolo serie) */
#define GUI_OK              0
#define GUI_ERR_CRC         1
#define GUI_ERR_SIZE        2
#define GUI_ERR_PACK        3
#define GUI_ERR_FLASH       4
#define GUI_ERR_ARG         5

typedef enum { GUI_KEY_NONE = 0, GUI_KEY_UP, GUI_KEY_DOWN, GUI_KEY_OK, GUI_KEY_BACK } GuiKey_t;

/* ---- Paquete ---- */
void           GUI_Init(void);
uint8_t        GUI_Validate(const uint8_t *pack, uint32_t len);   /* GUI_OK o error      */
uint8_t        GUI_SetPack(const uint8_t *pack, uint32_t len);    /* activa y muestra 0  */
const uint8_t *GUI_Pack(void);
uint16_t       GUI_PackSize(void);
uint8_t       *GUI_RamBuffer(void);                               /* GUI_PACK_MAX bytes  */
void           GUI_Lock(uint8_t on);    /* 1 = no tocar el paquete (se está recibiendo) */
uint16_t       GUI_Crc16(const uint8_t *p, uint32_t n, uint16_t crc);

/* ---- Pantallas ---- */
void    GUI_Show(uint8_t screen);
uint8_t GUI_Current(void);
uint8_t GUI_ScreenCount(void);
void    GUI_Key(GuiKey_t k);

/* ---- Datos ---- */
void    GUI_SetValue(uint8_t id, int32_t v);     /* también alimenta los gráficos */
int32_t GUI_GetValue(uint8_t id);
void    GUI_ChartPush(uint8_t id, int32_t v);    /* solo historial                */
void    GUI_SetString(uint8_t id, const char *s);

/* ---- Dibujo ---- */
void GUI_Invalidate(void);
void GUI_Draw(void);        /* dibuja la pantalla actual en el búfer          */
void GUI_Task(void);        /* llamar en el bucle principal: refresca si cambió */

/* ---- Eventos (definilos en tu código; por defecto no hacen nada) ---- */
void GUI_OnSelect(uint8_t screen, uint8_t item);   /* ítem de menú sin destino */
void GUI_OnScreen(uint8_t screen);                 /* se mostró una pantalla   */

/* ---- Base de tiempo (gui_tick.c) ---- */
void     Tick_Init(void);
uint32_t Tick_Ms(void);

#endif /* __GUI_H */
