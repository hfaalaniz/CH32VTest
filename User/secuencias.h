/********************************************************************
 * secuencias.h - 11 secuencias de encendido para LED1/LED2
 * Placa YD-CH32V307VCT6 (LED1 = PA15, LED2 = PB4). Requiere leds.c
 ********************************************************************/
#ifndef __SECUENCIAS_H
#define __SECUENCIAS_H

#include <stdint.h>

#define SEQ_COUNT 11

/* Colores de los LEDs: si en tu placa están al revés, intercambialos */
#define LED_AZUL  LED1
#define LED_ROJO  LED2

void Seq_Parpadeo(void);        /* 1  Ambos parpadean juntos           */
void Seq_Alternado(void);       /* 2  Alternan LED1 / LED2             */
void Seq_Latido(void);          /* 3  Doble pulso tipo corazón         */
void Seq_SOS(void);             /* 4  SOS en código Morse              */
void Seq_ContadorBinario(void); /* 5  Cuenta 0..3 en binario           */
void Seq_Estroboscopio(void);   /* 6  Ráfagas rápidas alternadas       */
void Seq_Respiracion(void);     /* 7  Fade in/out (PWM por software)   */
void Seq_CruceFade(void);       /* 8  Uno sube mientras el otro baja   */
void Seq_Aceleracion(void);     /* 9  Alternado que acelera y frena    */
void Seq_Aleatorio(void);       /* 10 Encendidos pseudoaleatorios      */
void Seq_Onda(void);            /* 11 Azul y rojo: 1s in+2s on+1s out  */

/* Ejecuta la secuencia n (0..SEQ_COUNT-1) */
void Seq_Run(uint8_t n);
extern const char *const SeqNombre[SEQ_COUNT];

#endif /* __SECUENCIAS_H */
