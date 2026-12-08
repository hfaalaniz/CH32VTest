/********************************************************************
 * main.c - Demo GLCD ST7920 128x64 + secuencias de LEDs
 * Placa YD-CH32V307VCT6
 ********************************************************************/
#include "debug.h"
#include "leds.h"
#include "secuencias.h"
#include "st7920.h"
#include <stdio.h>

static void demo_texto(void)
{
    ST7920_TextMode();
    ST7920_TextClear();
    ST7920_TextPrint(0, 0, "  CH32V307VCT6  ");
    ST7920_TextPrint(1, 0, "  GLCD ST7920   ");
    ST7920_TextPrint(2, 0, "  128 x 64 px   ");
    ST7920_TextPrint(3, 0, "  ElectroNet    ");
    Delay_Ms(2500);
}

static void demo_grafico(void)
{
    ST7920_GraphicMode();

    /* Pantalla 1: figuras */
    ST7920_Clear();
    ST7920_Rect(0, 0, 128, 64, PX_ON);
    ST7920_Print(6, 4, "RISC-V 144MHz", 1, PX_ON);
    ST7920_Line(0, 14, 127, 14, PX_ON);
    ST7920_Circle(24, 40, 18, PX_ON);
    ST7920_FillCircle(24, 40, 8, PX_ON);
    ST7920_Rect(50, 22, 30, 36, PX_ON);
    ST7920_FillRect(54, 26, 22, 28, PX_XOR);
    for (int16_t i = 0; i < 40; i += 4) ST7920_Line(88, 58, 88 + i, 20, PX_ON);
    ST7920_Update();
    Delay_Ms(2500);

    /* Pantalla 2: texto escalado */
    ST7920_Clear();
    ST7920_Print(4, 4, "ST7920", 3, PX_ON);
    ST7920_Print(4, 34, "Hola Fabian!", 1, PX_ON);
    ST7920_Print(4, 48, "Escala 1, 2 y 3", 1, PX_ON);
    ST7920_Update();
    Delay_Ms(2500);

    /* Pantalla 3: barra de progreso animada */
    char txt[16];
    for (uint8_t p = 0; p <= 100; p += 5) {
        ST7920_Clear();
        ST7920_Print(28, 10, "Cargando", 1, PX_ON);
        ST7920_Rect(10, 28, 108, 14, PX_ON);
        ST7920_FillRect(12, 30, (int16_t)(104 * p / 100), 10, PX_ON);
        sprintf(txt, "%3d %%", p);
        ST7920_Print(46, 48, txt, 1, PX_ON);
        ST7920_Update();
    }
    Delay_Ms(1000);
}

/* Muestra en el LCD qué secuencia de LEDs se está ejecutando */
static void pantalla_secuencia(uint8_t n)
{
    char txt[20];
    ST7920_Clear();
    ST7920_Rect(0, 0, 128, 64, PX_ON);
    ST7920_FillRect(0, 0, 128, 14, PX_ON);
    ST7920_Print(22, 4, "SECUENCIA LED", 1, PX_OFF);
    sprintf(txt, "%d/%d", n + 1, SEQ_COUNT);
    ST7920_Print(46, 20, txt, 2, PX_ON);
    ST7920_Print(6, 44, SeqNombre[n], 1, PX_ON);
    ST7920_Update();
}

int main(void)
{
    NVIC_PriorityGroupConfig(NVIC_PriorityGroup_2);
    SystemCoreClockUpdate();
    Delay_Init();
    USART_Printf_Init(115200);
    printf("SystemClk: %d\r\n", SystemCoreClock);

    LED_Init();
    ST7920_Init();

    demo_texto();
    demo_grafico();

    while (1)
    {
        for (uint8_t n = 0; n < SEQ_COUNT; n++)
        {
            printf("Secuencia %d: %s\r\n", n + 1, SeqNombre[n]);
            pantalla_secuencia(n);
            Seq_Run(n);
            LED_AllOff();
            Delay_Ms(800);
        }
    }
}
