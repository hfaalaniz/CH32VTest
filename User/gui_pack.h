/********************************************************************
 * gui_pack.h - Pantallas del proyecto "Demo CH32V307"
 * Generado por GlcdDesigner el 2026-12-09 00:21. No editar a mano.
 ********************************************************************/
#ifndef GUI_PACK_H
#define GUI_PACK_H

#include <stdint.h>

#define GUI_PACK_SIZE  654
extern const uint8_t GUI_PACK[GUI_PACK_SIZE];

/* Pantallas (para GUI_Show) */
#define SCR_INICIO                   0
#define SCR_SENSORES                 1
#define SCR_GRAFICO                  2
#define SCR_MEDIDOR                  3
#define SCR_SISTEMA                  4
#define SCR_ACERCA                   5

/* Variables numéricas (para GUI_SetValue) */
#define VAR_TEMP                     0
#define VAR_HUM                      1
#define VAR_RPM                      2
#define VAR_UPTIME                   3

/* Variables de texto (para GUI_SetString) */
#define STR_ESTADO                   0
#define STR_FLASH                    1
#define STR_LED                      2

#endif /* GUI_PACK_H */
