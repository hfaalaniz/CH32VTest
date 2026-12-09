/********************************************************************
 * main.c - Pantallas GLCD diseñadas con GlcdDesigner
 * Placa YD-CH32V307VCT6 + GLCD ST7920 128x64 (modo serie)
 *
 * Al arrancar:
 *   1. Si la flash W25Q32 tiene un paquete válido, lo usa.
 *   2. Si no, usa GUI_PACK (gui_pack.c, exportado desde el diseñador).
 * Desde la PC (USART1, 115200) se pueden enviar pantallas en vivo,
 * cambiar valores, simular teclas y grabar en la flash.
 *
 * Teclas: PE0 arriba, PE1 abajo, PE2 OK, PE3 atrás (a GND).
 ********************************************************************/
#include "debug.h"
#include "leds.h"
#include "st7920.h"
#include "gui.h"
#include "gui_pack.h"
#include "gui_proto.h"
#include "gui_flash.h"
#include "gui_keys.h"

#define DEMO_PAUSE_MS  5000   /* si la PC manda valores, la demo se detiene este tiempo */

static uint8_t led2_on;

/* Ítem de menú sin pantalla destino ("Alternar LED" en la demo) */
void GUI_OnSelect(uint8_t screen, uint8_t item)
{
    printf("GUI_OnSelect(pantalla %d, item %d)\r\n", screen, item);
    if (screen == SCR_INICIO && item == 5) {
        led2_on = !led2_on;
        led2_on ? LED_On(LED2) : LED_Off(LED2);
        GUI_SetString(STR_LED, led2_on ? "ON" : "OFF");
    }
}

void GUI_OnScreen(uint8_t screen)
{
    printf("Pantalla %d\r\n", screen);
}

/* Valores de ejemplo mientras no llegan datos reales */
static void demo_values(uint32_t now)
{
    static uint32_t next, seed = 12345;
    static int32_t temp = 235, hum = 48, rpm = 0, rpm_dir = 37;
    if ((int32_t)(now - next) < 0) return;
    next = now + 250;

    seed = seed * 1664525UL + 1013904223UL;
    temp += (int32_t)((seed >> 16) % 7) - 3;               /* 23,5 °C ± deriva */
    if (temp < 180) temp = 180;
    if (temp > 320) temp = 320;
    hum += (int32_t)((seed >> 8) % 3) - 1;
    if (hum < 30) hum = 30;
    if (hum > 70) hum = 70;
    rpm += rpm_dir;
    if (rpm > 3000 || rpm < 0) { rpm_dir = -rpm_dir; rpm += 2 * rpm_dir; }

    GUI_SetValue(VAR_TEMP, temp);
    GUI_SetValue(VAR_HUM, hum);
    GUI_SetValue(VAR_RPM, rpm);
}

int main(void)
{
    NVIC_PriorityGroupConfig(NVIC_PriorityGroup_2);
    SystemCoreClockUpdate();
    Delay_Init();
    USART_Printf_Init(115200);
    printf("\r\nGLCD Designer runtime - SystemClk %d\r\n", (int)SystemCoreClock);

    LED_Init();
    ST7920_Init();
    ST7920_GraphicMode();
    Tick_Init();
    Keys_Init();
    GUI_ProtoInit();
    GUI_Init();

    uint32_t id = W25Q_Init();
    if (id) printf("Flash W25Q detectada, JEDEC %06X\r\n", (unsigned)id);
    else    printf("Flash W25Q NO detectada (revisar pines en gui_flash.h)\r\n");

    if (id && GUI_FlashLoad() == GUI_OK) printf("Pantallas cargadas desde la flash\r\n");
    else if (GUI_SetPack(GUI_PACK, GUI_PACK_SIZE) == GUI_OK) printf("Pantallas compiladas (%d bytes)\r\n", GUI_PACK_SIZE);
    else printf("GUI_PACK invalido\r\n");

    GUI_SetString(STR_ESTADO, "OK");
    GUI_SetString(STR_FLASH, id ? "W25Q32" : "no detect.");
    GUI_SetString(STR_LED, "OFF");

    uint32_t last_sec = 0, uptime = 0;
    while (1)
    {
        uint32_t now = Tick_Ms();

        GUI_ProtoTask();

        GuiKey_t k = Keys_Read();
        if (k != GUI_KEY_NONE) GUI_Key(k);

        if (now - last_sec >= 1000) {
            last_sec += 1000;
            GUI_SetValue(VAR_UPTIME, (int32_t)++uptime);
            LED_Toggle(LED1);                              /* latido */
        }

        if (now - GUI_ProtoLastValue() > DEMO_PAUSE_MS || GUI_ProtoLastValue() == 0)
            demo_values(now);

        GUI_Task();
    }
}
