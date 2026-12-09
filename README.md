# CH32VTest

Pruebas con la placa **YD-CH32V307VCT6** (RISC-V CH32V307VCT6, 144 MHz): LEDs de la placa, secuencias de encendido, un display gráfico **GLCD 128x64 ST7920** en modo serie y **GLCD Designer**, un framework en C# WinForms (.NET 10) para diseñar pantallas y cargarlas en la placa.

Proyecto de **MounRiver Studio** con la librería estándar de WCH, programado con **WCH-Link** (SWD).

## Contenido

```
User/                Firmware
├── main.c           Demo de pantallas: valores, teclas, protocolo serie y flash
├── gui*.c / .h      Motor de pantallas, protocolo USART1, flash W25Q32, teclas
├── gui_pack.c / .h  Pantallas exportadas por el diseñador
├── st7920.h/.c      Driver del ST7920: modo texto, modo gráfico, figuras y fuente 5x7
├── leds.h / leds.c  LED1 (PA15) y LED2 (PB4)
└── secuencias.h/.c  11 efectos de LEDs (incluye "Onda" azul/rojo con PWM por software)
Designer/            GLCD Designer (C# WinForms .NET 10) — ver Designer/README.md
docs/
└── index.html       Pinout interactivo de la placa, display, conexionado y firmware
```

## Uso

1. Crear un proyecto CH32V307VCT6 en MounRiver Studio.
2. Copiar los archivos de `User/` a la carpeta `User/` del proyecto (reemplazando `main.c`).
   El `main.c` anterior (demo de LEDs y LCD) está en el historial de git.
3. Compilar y grabar con el WCH-Link.
4. Consola de depuración: `printf` por USART1 (PA9 TX) a 115200 baudios.

## Conexión del display ST7920 (modo serie)

| LCD | Señal | Placa |
|---|---|---|
| 1 GND | Masa | GND |
| 2 VCC | 5 V | 5V |
| 4 RS | CS | PB12 |
| 5 R/W | SID (datos) | PB15 |
| 6 E | SCLK (reloj) | PB13 |
| 15 PSB | Modo serie | GND |
| 17 RST | Reset | PB14 |
| 19 BLA | Luz de fondo + | 5V |
| 20 BLK | Luz de fondo − | GND |

DB0–DB7, V0, NC y VOUT quedan sin conectar. El contraste se ajusta con el potenciómetro RV1 del módulo.

## GLCD Designer

Diseñás las pantallas en la PC y llegan a la placa como código C compilado, enviadas en vivo por USB-serie o grabadas en la flash W25Q32. Detalles en [Designer/README.md](Designer/README.md) y el formato en [Designer/FORMATO.md](Designer/FORMATO.md).

| Función | Pines |
|---|---|
| USB-serie (diseñador) | PA9 TX · PA10 RX |
| Pulsadores (a GND) | PE0 arriba · PE1 abajo · PE2 OK · PE3 atrás |

## Conector SWD

De izquierda a derecha (junto a BOOT0): **GND · SWCLK (PA14) · SWDIO (PA13) · 3V3**. Invertir SWCLK y SWDIO impide programar el chip.

## Pinout interactivo

Abrir `docs/index.html` en el navegador (o activar GitHub Pages con la carpeta `docs/`).

---

**Fabian Alaniz** · ElectroNet

- Web: [www.electronet.dev](https://www.electronet.dev/) · [www.developers-soft.com](https://www.developers-soft.com/)
- GitHub: [hfaalaniz](https://github.com/hfaalaniz)
- Email: contacto@electronet.dev
- Móvil / WhatsApp: +549-351-284-8802
