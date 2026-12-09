# GLCD Designer

Framework en **C# WinForms (.NET 10)** para diseñar pantallas del display **GLCD ST7920 128x64** y usarlas en el **CH32V307VCT6** (placa YD-CH32V307VCT6).

Las pantallas se dibujan en la PC y llegan a la placa de tres formas. Las tres usan el mismo paquete binario, así que podés probar cuál te conviene sin rehacer nada:

| Modo | Cómo | Cuándo conviene |
|---|---|---|
| **Código C** | *Archivo → Exportar código C* genera `gui_pack.c` / `gui_pack.h` en `User/` | Producto final: las pantallas quedan dentro del firmware |
| **Envío en vivo** | **F5**: manda el proyecto por USB-serie a la RAM y se ve al instante | Mientras diseñás: probás en el LCD real sin recompilar |
| **Flash W25Q32** | **F7**: lo envía y lo graba en la flash SPI de la placa | Cambiar pantallas en campo sin reprogramar el MCU |

Al encender, el firmware usa el paquete de la flash si hay uno válido; si no, el compilado.

## Contenido

```
Designer/
├── GlcdDesigner.sln
├── Glcd.Core/        Biblioteca: modelo, renderizador, paquete, generador C, protocolo (sin dependencias)
├── GlcdDesigner/     Aplicación WinForms (.NET 10, System.IO.Ports)
├── Glcd.Cli/         Herramienta de consola: exportar y renderizar sin abrir la app
├── samples/demo.glcd Proyecto de demostración (6 pantallas)
└── FORMATO.md        Formato del paquete y del protocolo serie
User/
├── gui.c / gui.h            Motor que interpreta el paquete y dibuja
├── gui_proto.c / .h         Protocolo serie (USART1, 115200)
├── gui_flash.c / .h         Driver W25Q32 + guardar/cargar paquete
├── gui_keys.c / .h          Pulsadores con antirrebote + base de tiempo TIM6
├── gui_pack.c / .h          Paquete exportado (lo regenera el diseñador)
└── main.c                   Demo: valores simulados, teclas, eventos de menú
```

## Compilar y ejecutar la aplicación

Requisitos: Windows, [.NET 10 SDK](https://dotnet.microsoft.com/download) y, opcionalmente, una versión de Visual Studio con soporte para .NET 10.

```powershell
cd Designer
dotnet run --project GlcdDesigner
# o abrir GlcdDesigner.sln en Visual Studio
```

Para abrir el ejemplo: *Archivo → Abrir* → `samples/demo.glcd`.

## Elementos disponibles

| Estáticos | Con datos (los actualiza el firmware) | Navegación |
|---|---|---|
| Texto (fuente 5x7, escala 1–4) | **Valor**: número con decimales y unidad | **Menú**: lista con desplazamiento; cada ítem puede ir a otra pantalla |
| Línea, rectángulo, círculo (con o sin relleno) | **Barra** horizontal o vertical | **Volver a**: pantalla a la que lleva la tecla ATRÁS |
| Imagen (PNG/BMP/JPG con umbral o tramado) | **Medidor** semicircular con aguja | |
| | **Gráfico** con las últimas muestras | |
| | **Cadena** de texto variable | |

Cada elemento puede dibujarse encendiendo, apagando o invirtiendo (XOR) píxeles, y cada pantalla puede tener el fondo invertido.

## Uso en el firmware

```c
#include "gui.h"
#include "gui_pack.h"     /* SCR_..., VAR_..., STR_... generados */

GUI_Init();
GUI_SetPack(GUI_PACK, GUI_PACK_SIZE);

GUI_SetValue(VAR_TEMP, 235);          /* 23,5 si el Valor tiene 1 decimal */
GUI_SetString(STR_ESTADO, "OK");
GUI_Show(SCR_SENSORES);
GUI_Key(GUI_KEY_DOWN);                /* o Keys_Read() con pulsadores */

while (1) { GUI_ProtoTask(); GUI_Task(); }   /* GUI_Task redibuja solo si algo cambió */

/* Ítem de menú sin pantalla destino */
void GUI_OnSelect(uint8_t screen, uint8_t item) { ... }
```

Los nombres de variables que ponés en el diseñador (`temp`, `estado`) se convierten en `VAR_TEMP`, `STR_ESTADO` en `gui_pack.h`.

## Conexiones

| Función | Pines |
|---|---|
| GLCD ST7920 | PB12 CS · PB13 SCLK · PB15 SID · PB14 RST (ver la página de pinout) |
| USB-serie (diseñador) | PA9 → RX del adaptador · PA10 ← TX del adaptador · GND |
| Pulsadores (a GND) | PE0 arriba · PE1 abajo · PE2 OK · PE3 atrás |
| Flash W25Q32 | **Por confirmar**: el driver usa PA4 CS, PA5 CLK, PA6 DO, PA7 DI |

**Flash:** no encontré documentado a qué pines va la W25Q32 de la placa. Al arrancar el firmware lee su ID JEDEC: si no responde, avisa por la consola y el diseñador muestra *flash no detectada*. Seguí con el multímetro las patas 1, 2, 5 y 6 del chip de 8 patas hasta el MCU y ajustá los `#define` de `gui_flash.h`. Mientras tanto, los modos de código C y de envío en vivo funcionan igual.

## Teclado en el diseñador

| Tecla | Acción |
|---|---|
| Flechas / Ctrl+flechas | Mover 1 / 8 px |
| Shift+flechas | Cambiar tamaño (o escala / dígitos) |
| Supr · Ctrl+D | Eliminar · duplicar |
| Ctrl+Z · Ctrl+Y | Deshacer · rehacer |
| F5 · F6 · F7 | Enviar en vivo · mostrar pantalla · grabar en flash |
| Simular: ↑ ↓ Enter Esc | Navegar menús y pantallas como en la placa |

## Línea de comandos

```powershell
dotnet run --project Glcd.Cli -- export samples/demo.glcd ../User   # gui_pack.c/.h + .gpk
dotnet run --project Glcd.Cli -- render samples/demo.glcd salida    # .pbm por pantalla
```

## Verificación

- El motor en C (`gui.c` + `st7920.c`) compilado en la PC produce **las mismas imágenes píxel por píxel** que el diseñador: 6 pantallas de la demo y 160 pantallas aleatorias con todos los elementos, modos y fondos invertidos.
- La navegación con teclas coincide en 181 secuencias.
- El protocolo se probó con el cliente de C# contra `gui_proto.c` emulado: envío por bloques, rechazo de paquetes corruptos o demasiado grandes y comandos inválidos.
- El firmware completo compila y enlaza con el SDK de WCH (≈25 KB de flash, ≈24 KB de RAM).
- La app WinForms no se pudo compilar en el entorno de desarrollo (sin acceso a NuGet); sus tipos se verificaron contra WinForms de Mono. El driver de la W25Q32 no se probó con el chip real.
