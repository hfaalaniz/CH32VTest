# CH32VTest

Pruebas con la placa **YD-CH32V307VCT6** (RISC-V CH32V307VCT6, 144 MHz): LEDs de la placa, 11 secuencias de encendido y un display gráfico **GLCD 128x64 ST7920** en modo serie.

Proyecto de **MounRiver Studio** con la librería estándar de WCH, programado con **WCH-Link** (SWD).

## Contenido

```
User/
├── main.c           Programa principal: demo del LCD + secuencias de LEDs
├── leds.h / leds.c  LED1 (PA15) y LED2 (PB4)
├── secuencias.h/.c  11 efectos de LEDs (incluye "Onda" azul/rojo con PWM por software)
└── st7920.h/.c      Driver del ST7920: modo texto, modo gráfico, figuras y fuente 5x7
docs/
└── index.html       Pinout interactivo de la placa, display, conexionado y firmware
```

## Uso

1. Crear un proyecto CH32V307VCT6 en MounRiver Studio.
2. Copiar los archivos de `User/` a la carpeta `User/` del proyecto (reemplazando `main.c`).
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
