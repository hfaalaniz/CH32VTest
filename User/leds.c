/********************************************************************
 * leds.c - Control de LEDs de la placa CH32V307V-EVT
 ********************************************************************/
#include "leds.h"
#include "debug.h"   /* Delay_Ms() */

typedef struct {
    GPIO_TypeDef *port;
    uint16_t      pin;
} LedDef_t;

static const LedDef_t leds[LED_COUNT] = {
    { LED1_PORT, LED1_PIN },
    { LED2_PORT, LED2_PIN },
};

static void led_write(Led_t led, uint8_t on)
{
    if (led >= LED_COUNT) return;
#if LED_ACTIVE_LOW
    on = !on;
#endif
    GPIO_WriteBit(leds[led].port, leds[led].pin, on ? Bit_SET : Bit_RESET);
}

void LED_Init(void)
{
    GPIO_InitTypeDef gpio = {0};

    RCC_APB2PeriphClockCmd(LED1_RCC | LED2_RCC, ENABLE);

    gpio.GPIO_Mode  = GPIO_Mode_Out_PP;
    gpio.GPIO_Speed = GPIO_Speed_50MHz;

    for (int i = 0; i < LED_COUNT; i++) {
        gpio.GPIO_Pin = leds[i].pin;
        GPIO_Init(leds[i].port, &gpio);
    }
    LED_AllOff();
}

void LED_On(Led_t led)  { led_write(led, 1); }
void LED_Off(Led_t led) { led_write(led, 0); }

void LED_Toggle(Led_t led)
{
    if (led >= LED_COUNT) return;
    leds[led].port->OUTDR ^= leds[led].pin;
}

void LED_AllOn(void)  { for (int i = 0; i < LED_COUNT; i++) LED_On((Led_t)i); }
void LED_AllOff(void) { for (int i = 0; i < LED_COUNT; i++) LED_Off((Led_t)i); }

void LED_Blink(Led_t led, uint8_t veces, uint16_t ms)
{
    while (veces--) {
        LED_On(led);  Delay_Ms(ms);
        LED_Off(led); Delay_Ms(ms);
    }
}
