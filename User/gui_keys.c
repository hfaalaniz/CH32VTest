/********************************************************************
 * gui_keys.c - Lectura con antirrebote y autorrepetición
 * gui_tick.c está al final: base de tiempo de 1 ms con TIM6.
 ********************************************************************/
#include "gui_keys.h"
#include "ch32v30x.h"

#ifndef GUI_IRQ
#define GUI_IRQ __attribute__((interrupt("WCH-Interrupt-fast")))
#endif

static const uint16_t pins[4] = { KEY_PIN_UP, KEY_PIN_DOWN, KEY_PIN_OK, KEY_PIN_BACK };
static uint8_t  stable, last_raw;
static uint32_t changed_at, pressed_at, repeat_at;

void Keys_Init(void)
{
    GPIO_InitTypeDef g = {0};
    RCC_APB2PeriphClockCmd(KEYS_RCC, ENABLE);
    g.GPIO_Pin = KEY_PIN_UP | KEY_PIN_DOWN | KEY_PIN_OK | KEY_PIN_BACK;
    g.GPIO_Mode = GPIO_Mode_IPU;
    GPIO_Init(KEYS_PORT, &g);
}

GuiKey_t Keys_Read(void)
{
    uint32_t now = Tick_Ms();
    uint8_t raw = 0;
    for (uint8_t i = 0; i < 4; i++)
        if ((KEYS_PORT->INDR & pins[i]) == 0) raw |= (uint8_t)(1 << i);   /* activo en bajo */

    if (raw != last_raw) { last_raw = raw; changed_at = now; return GUI_KEY_NONE; }
    if (now - changed_at < KEY_DEBOUNCE_MS) return GUI_KEY_NONE;

    uint8_t pressed = (uint8_t)(raw & ~stable);
    stable = raw;
    for (uint8_t i = 0; i < 4; i++)
        if (pressed & (1 << i)) { pressed_at = repeat_at = now; return (GuiKey_t)(i + 1); }

    /* autorrepetición solo para ARRIBA / ABAJO */
    for (uint8_t i = 0; i < 2; i++)
        if ((stable & (1 << i)) && now - pressed_at >= KEY_REPEAT_MS && now - repeat_at >= KEY_RATE_MS) {
            repeat_at = now;
            return (GuiKey_t)(i + 1);
        }
    return GUI_KEY_NONE;
}

/* ------------------------------------------------------------------ */
/* Base de tiempo: TIM6 a 1 kHz                                        */
/* ------------------------------------------------------------------ */
static volatile uint32_t ms;

void TIM6_IRQHandler(void) GUI_IRQ;

void TIM6_IRQHandler(void)
{
    if (TIM_GetITStatus(TIM6, TIM_IT_Update) != RESET) {
        TIM_ClearITPendingBit(TIM6, TIM_IT_Update);
        ms++;
    }
}

void Tick_Init(void)
{
    RCC_ClocksTypeDef clk;
    TIM_TimeBaseInitTypeDef t = {0};
    NVIC_InitTypeDef n = {0};

    RCC_GetClocksFreq(&clk);
    /* si APB1 está dividido, el reloj de los timers es el doble de PCLK1 */
    uint32_t timclk = clk.PCLK1_Frequency * (((RCC->CFGR0 & RCC_PPRE1) == RCC_PPRE1_DIV1) ? 1 : 2);

    RCC_APB1PeriphClockCmd(RCC_APB1Periph_TIM6, ENABLE);
    t.TIM_Prescaler = (uint16_t)(timclk / 1000000UL - 1);   /* 1 MHz */
    t.TIM_Period = 1000 - 1;                                 /* 1 ms  */
    t.TIM_CounterMode = TIM_CounterMode_Up;
    TIM_TimeBaseInit(TIM6, &t);
    TIM_ITConfig(TIM6, TIM_IT_Update, ENABLE);

    n.NVIC_IRQChannel = TIM6_IRQn;
    n.NVIC_IRQChannelPreemptionPriority = 2;
    n.NVIC_IRQChannelSubPriority = 0;
    n.NVIC_IRQChannelCmd = ENABLE;
    NVIC_Init(&n);
    TIM_Cmd(TIM6, ENABLE);
}

uint32_t Tick_Ms(void) { return ms; }
