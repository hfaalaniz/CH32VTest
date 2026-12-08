/********************************************************************
 * leds.h - Control de LEDs de la placa CH32V307V-EVT
 *
 * Placa YD-CH32V307VCT6: LED1 -> PA15, LED2 -> PB4 (fijos en la placa).
 * Si no encienden/apagan como se espera, invertir LED_ACTIVE_LOW.
 ********************************************************************/
#ifndef __LEDS_H
#define __LEDS_H

#include "ch32v30x.h"

/* ---- Configuración: cambiar aquí si usás otros pines ---- */
/* Placa YD-CH32V307VCT6 (VCC-GND): LEDs soldados en la placa */
#define LED1_PORT       GPIOA
#define LED1_PIN        GPIO_Pin_15
#define LED1_RCC        RCC_APB2Periph_GPIOA

#define LED2_PORT       GPIOB
#define LED2_PIN        GPIO_Pin_4
#define LED2_RCC        RCC_APB2Periph_GPIOB

#define LED_ACTIVE_LOW  1   /* 1 = enciende con 0 (placa EVT), 0 = enciende con 1 */

typedef enum { LED1 = 0, LED2, LED_COUNT } Led_t;

void LED_Init(void);
void LED_On(Led_t led);
void LED_Off(Led_t led);
void LED_Toggle(Led_t led);
void LED_AllOn(void);
void LED_AllOff(void);
void LED_Blink(Led_t led, uint8_t veces, uint16_t ms);

#endif /* __LEDS_H */
