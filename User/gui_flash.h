/********************************************************************
 * gui_flash.h - Flash SPI W25Q32 (SPI por software) y guardado de pantallas
 *
 * IMPORTANTE: no encontré documentado a qué pines va la W25Q32 de la
 * placa YD-CH32V307VCT6. Por defecto se usan los de SPI1 (PA4..PA7).
 * Al arrancar se lee el JEDEC ID: si no responde, W25Q_Present() = 0
 * y el diseñador avisa "flash no detectada". Medí con el multímetro
 * desde los pines del chip de 8 patas y ajustá los #define.
 *
 *   W25Q32 pin 1 /CS  -> FLASH_CS
 *   W25Q32 pin 2 DO   -> FLASH_MISO
 *   W25Q32 pin 5 DI   -> FLASH_MOSI
 *   W25Q32 pin 6 CLK  -> FLASH_SCK
 ********************************************************************/
#ifndef __GUI_FLASH_H
#define __GUI_FLASH_H

#include <stdint.h>

#define FLASH_PORT_CS    GPIOA
#define FLASH_PIN_CS     GPIO_Pin_4
#define FLASH_PORT_SCK   GPIOA
#define FLASH_PIN_SCK    GPIO_Pin_5
#define FLASH_PORT_MISO  GPIOA
#define FLASH_PIN_MISO   GPIO_Pin_6
#define FLASH_PORT_MOSI  GPIOA
#define FLASH_PIN_MOSI   GPIO_Pin_7
#define FLASH_RCC        RCC_APB2Periph_GPIOA

#define GUI_FLASH_ADDR   0x000000UL   /* dirección del paquete en la flash */

uint32_t W25Q_Init(void);             /* devuelve el JEDEC ID (0 si no hay chip) */
uint8_t  W25Q_Present(void);
void     W25Q_Read(uint32_t addr, uint8_t *buf, uint32_t len);
void     W25Q_EraseSector(uint32_t addr);                     /* 4 KB */
void     W25Q_Write(uint32_t addr, const uint8_t *buf, uint32_t len);   /* zona ya borrada */

uint8_t  GUI_FlashSave(const uint8_t *pack, uint16_t len);    /* GUI_OK o error */
uint8_t  GUI_FlashLoad(void);                                 /* copia a RAM y activa */

#endif /* __GUI_FLASH_H */
