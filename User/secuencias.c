/********************************************************************
 * secuencias.c - 10 secuencias de encendido para LED1/LED2
 ********************************************************************/
#include "secuencias.h"
#include "leds.h"
#include "debug.h"   /* Delay_Ms(), Delay_Us() */

/* ---------- utilidades ---------- */

/* Pone ambos LEDs según una máscara: bit0 = LED1, bit1 = LED2 */
static void set_mask(uint8_t m)
{
    (m & 0x01) ? LED_On(LED1) : LED_Off(LED1);
    (m & 0x02) ? LED_On(LED2) : LED_Off(LED2);
}

/* PWM por software: un período de 1 ms con brillo 0..100 para cada LED */
#define PWM_PASOS 100
static void pwm_ciclo(uint8_t b1, uint8_t b2)
{
    for (uint8_t i = 0; i < PWM_PASOS; i++) {
        (i < b1) ? LED_On(LED1) : LED_Off(LED1);
        (i < b2) ? LED_On(LED2) : LED_Off(LED2);
        Delay_Us(10);
    }
}

/* Mantiene un brillo durante 'ms' milisegundos */
static void pwm_hold(uint8_t b1, uint8_t b2, uint16_t ms)
{
    while (ms--) pwm_ciclo(b1, b2);
}

/* Curva gamma aproximada (brillo percibido más lineal) */
static uint8_t gam(uint8_t x)
{
    return (uint8_t)(((uint16_t)x * x) / 100);
}

/* Generador pseudoaleatorio (LCG) */
static uint32_t semilla = 0x1234ABCD;
static uint32_t rnd(void)
{
    semilla = semilla * 1664525UL + 1013904223UL;
    return semilla >> 16;
}

/* ---------- 1. Parpadeo conjunto ---------- */
void Seq_Parpadeo(void)
{
    for (int i = 0; i < 6; i++) {
        LED_AllOn();  Delay_Ms(300);
        LED_AllOff(); Delay_Ms(300);
    }
}

/* ---------- 2. Alternado ---------- */
void Seq_Alternado(void)
{
    for (int i = 0; i < 8; i++) {
        set_mask(0x01); Delay_Ms(250);
        set_mask(0x02); Delay_Ms(250);
    }
    LED_AllOff();
}

/* ---------- 3. Latido (doble pulso) ---------- */
void Seq_Latido(void)
{
    for (int i = 0; i < 5; i++) {
        LED_AllOn();  Delay_Ms(90);
        LED_AllOff(); Delay_Ms(120);
        LED_AllOn();  Delay_Ms(90);
        LED_AllOff(); Delay_Ms(700);
    }
}

/* ---------- 4. SOS en Morse ---------- */
#define MORSE_U 150  /* unidad de tiempo en ms */
static void morse(uint8_t largo)
{
    LED_AllOn();  Delay_Ms(largo ? 3 * MORSE_U : MORSE_U);
    LED_AllOff(); Delay_Ms(MORSE_U);
}
void Seq_SOS(void)
{
    for (int r = 0; r < 2; r++) {
        for (int i = 0; i < 3; i++) morse(0);   /* S ... */
        Delay_Ms(2 * MORSE_U);
        for (int i = 0; i < 3; i++) morse(1);   /* O --- */
        Delay_Ms(2 * MORSE_U);
        for (int i = 0; i < 3; i++) morse(0);   /* S ... */
        Delay_Ms(6 * MORSE_U);
    }
}

/* ---------- 5. Contador binario 0..3 ---------- */
void Seq_ContadorBinario(void)
{
    for (int r = 0; r < 3; r++)
        for (uint8_t n = 0; n < 4; n++) {
            set_mask(n);
            Delay_Ms(400);
        }
    LED_AllOff();
}

/* ---------- 6. Estroboscopio ---------- */
void Seq_Estroboscopio(void)
{
    for (int r = 0; r < 4; r++) {
        for (int i = 0; i < 4; i++) { set_mask(0x01); Delay_Ms(30); LED_AllOff(); Delay_Ms(50); }
        for (int i = 0; i < 4; i++) { set_mask(0x02); Delay_Ms(30); LED_AllOff(); Delay_Ms(50); }
    }
}

/* ---------- 7. Respiración (fade in/out) ---------- */
void Seq_Respiracion(void)
{
    for (int r = 0; r < 3; r++) {
        for (uint8_t b = 0; b <= 100; b += 2)  pwm_hold(gam(b), gam(b), 12);
        for (int8_t  b = 100; b >= 0; b -= 2)  pwm_hold(gam(b), gam(b), 12);
        pwm_hold(0, 0, 200);
    }
    LED_AllOff();
}

/* ---------- 8. Cruce de fade ---------- */
void Seq_CruceFade(void)
{
    for (int r = 0; r < 3; r++) {
        for (uint8_t b = 0; b <= 100; b += 2)  pwm_hold(gam(b), gam(100 - b), 10);
        for (int8_t  b = 100; b >= 0; b -= 2)  pwm_hold(gam(b), gam(100 - b), 10);
    }
    LED_AllOff();
}

/* ---------- 9. Aceleración / frenado ---------- */
void Seq_Aceleracion(void)
{
    uint16_t t;
    for (t = 400; t >= 40; t -= 40) { set_mask(0x01); Delay_Ms(t); set_mask(0x02); Delay_Ms(t); }
    for (int i = 0; i < 10; i++)    { set_mask(0x01); Delay_Ms(40); set_mask(0x02); Delay_Ms(40); }
    for (t = 40; t <= 400; t += 40) { set_mask(0x01); Delay_Ms(t); set_mask(0x02); Delay_Ms(t); }
    LED_AllOff();
}

/* ---------- 10. Aleatorio ---------- */
void Seq_Aleatorio(void)
{
    for (int i = 0; i < 30; i++) {
        set_mask((uint8_t)(rnd() & 0x03));
        Delay_Ms(60 + (rnd() % 240));
    }
    LED_AllOff();
}

/* ---------- 11. Onda: azul y luego rojo, 5 veces ----------
 * Por LED: fade in 1 s + encendido fijo 2 s + fade out 1 s = 4 s
 * Ciclo azul+rojo = 8 s, secuencia completa (x5) = 40 s          */
#define ONDA_FADE_MS   1000   /* duración de cada fade          */
#define ONDA_ON_MS     2000   /* tiempo a brillo máximo         */
#define ONDA_PASOS     50     /* pasos de brillo por fade (2%)  */

static void onda_led(Led_t led)
{
    const uint16_t ms_paso = ONDA_FADE_MS / ONDA_PASOS;   /* 20 ms */

    for (uint8_t i = 1; i <= ONDA_PASOS; i++) {           /* fade in: 2..100 % */
        uint8_t g = gam(i * 100 / ONDA_PASOS);
        pwm_hold(led == LED1 ? g : 0, led == LED2 ? g : 0, ms_paso);
    }

    LED_On(led);                                          /* encendido fijo */
    Delay_Ms(ONDA_ON_MS);

    for (uint8_t i = ONDA_PASOS; i > 0; i--) {            /* fade out: 98..0 % */
        uint8_t g = gam((i - 1) * 100 / ONDA_PASOS);
        pwm_hold(led == LED1 ? g : 0, led == LED2 ? g : 0, ms_paso);
    }
    LED_Off(led);
}

void Seq_Onda(void)
{
    for (int i = 0; i < 5; i++) {
        onda_led(LED_AZUL);
        onda_led(LED_ROJO);
    }
    LED_AllOff();
}

/* ---------- tabla de secuencias ---------- */
typedef void (*SeqFn)(void);
static const SeqFn tabla[SEQ_COUNT] = {
    Seq_Parpadeo, Seq_Alternado, Seq_Latido, Seq_SOS, Seq_ContadorBinario,
    Seq_Estroboscopio, Seq_Respiracion, Seq_CruceFade, Seq_Aceleracion, Seq_Aleatorio,
    Seq_Onda
};

const char *const SeqNombre[SEQ_COUNT] = {
    "Parpadeo", "Alternado", "Latido", "SOS", "Contador binario",
    "Estroboscopio", "Respiracion", "Cruce fade", "Aceleracion", "Aleatorio",
    "Onda azul/rojo"
};

void Seq_Run(uint8_t n)
{
    if (n < SEQ_COUNT) tabla[n]();
}
