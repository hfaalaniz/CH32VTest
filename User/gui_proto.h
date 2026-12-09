/********************************************************************
 * gui_proto.h - Protocolo serie con GlcdDesigner (USART1, 115200 8N1)
 *   TX = PA9, RX = PA10. Comparte USART1 con printf: el diseñador
 *   separa las tramas (AA 55 ...) del texto de depuración.
 ********************************************************************/
#ifndef __GUI_PROTO_H
#define __GUI_PROTO_H

#include <stdint.h>

#define GUI_PROTO_VERSION   1

void     GUI_ProtoInit(void);    /* después de USART_Printf_Init()            */
void     GUI_ProtoTask(void);    /* llamar en el bucle principal              */
uint32_t GUI_ProtoLastValue(void); /* Tick_Ms() del último SETVAL/SETSTR de la PC */

#endif /* __GUI_PROTO_H */
