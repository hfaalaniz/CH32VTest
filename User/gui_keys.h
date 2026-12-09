/********************************************************************
 * gui_keys.h - Pulsadores de navegación (a GND, con pull-up interno)
 *   Por defecto PE0 = ARRIBA, PE1 = ABAJO, PE2 = OK, PE3 = ATRÁS
 *   (conector izquierdo de la placa). Cambiá los #define si usás otros.
 ********************************************************************/
#ifndef __GUI_KEYS_H
#define __GUI_KEYS_H

#include "gui.h"

#define KEYS_PORT       GPIOE
#define KEYS_RCC        RCC_APB2Periph_GPIOE
#define KEY_PIN_UP      GPIO_Pin_0
#define KEY_PIN_DOWN    GPIO_Pin_1
#define KEY_PIN_OK      GPIO_Pin_2
#define KEY_PIN_BACK    GPIO_Pin_3

#define KEY_DEBOUNCE_MS 25
#define KEY_REPEAT_MS   400     /* espera antes de repetir ARRIBA/ABAJO */
#define KEY_RATE_MS     120     /* intervalo de repetición             */

void     Keys_Init(void);
GuiKey_t Keys_Read(void);       /* evento de pulsación o GUI_KEY_NONE   */

#endif /* __GUI_KEYS_H */
