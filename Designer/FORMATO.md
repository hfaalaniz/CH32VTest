# Formato de paquete de pantallas GLCD (`.gpk`, versión 1)

Un **paquete** contiene todas las pantallas de un proyecto. Es el mismo bloque de bytes en los tres modos de carga:

| Modo | Dónde vive el paquete |
|---|---|
| Código C | `const uint8_t GUI_PACK[]` en `gui_pack.c`, compilado en el firmware |
| Envío en vivo | Búfer en RAM del CH32V307, recibido por USART1 |
| Flash W25Q32 | Dirección `0x000000` de la flash SPI; se copia a RAM al arrancar |

Todos los enteros son **little-endian**. Las coordenadas son de 0 a 127 (X) y de 0 a 63 (Y).

## Cabecera del paquete (10 bytes + tabla)

| Offset | Tipo | Campo |
|---|---|---|
| 0 | `char[2]` | `'G' 'P'` |
| 2 | `u8` | versión = 1 |
| 3 | `u8` | cantidad de pantallas `N` |
| 4 | `u8` | cantidad de variables numéricas |
| 5 | `u8` | cantidad de variables de texto |
| 6 | `u16` | tamaño total del paquete en bytes |
| 8 | `u16` | CRC16 de los bytes `10 … total-1` |
| 10 | `u16[N]` | offset de cada pantalla desde el inicio del paquete |

CRC16: CCITT-FALSE (polinomio `0x1021`, valor inicial `0xFFFF`, sin reflexión, sin XOR final).

## Pantalla

| Offset | Tipo | Campo |
|---|---|---|
| 0 | `u8` | `'S'` |
| 1 | `u8` | flags: bit0 = fondo invertido |
| 2 | `u8` | pantalla a la que vuelve la tecla ATRÁS (`0xFF` = ninguna) |
| 3 | `u8` | cantidad de elementos |
| 4 | `u16` | tamaño de la pantalla en bytes (incluye esta cabecera) |
| 6 | … | elementos |

## Elemento

| Offset | Tipo | Campo |
|---|---|---|
| 0 | `u8` | tipo |
| 1 | `u8` | modo de dibujo: 0 = apagar, 1 = encender, 2 = invertir (XOR) |
| 2 | `u16` | largo del contenido |
| 4 | … | contenido según el tipo |

| Tipo | Nombre | Contenido |
|---|---|---|
| 1 | Texto | `x, y, escala, n, char[n]` |
| 2 | Línea | `x0, y0, x1, y1` |
| 3 | Rectángulo | `x, y, w, h, relleno` |
| 4 | Círculo | `x, y, r, relleno` |
| 5 | Imagen | `x, y, w, h, opaco, datos[((w+7)/8)·h]` (filas, bit7 = píxel izquierdo) |
| 6 | Valor | `var, x, y, escala, dígitos, decimales, n, sufijo[n]` |
| 7 | Barra | `var, x, y, w, h, i16 mín, i16 máx, vertical` |
| 8 | Medidor | `var, xc, yc, r, i16 mín, i16 máx` |
| 9 | Gráfico | `var, x, y, w, h, i16 mín, i16 máx` |
| 10 | Menú | `x, y, w, filas visibles, n ítems, { destino, largo, char[largo] } × n` |
| 11 | Cadena | `str, x, y, escala, largo máximo` |

Reglas de dibujo (idénticas en el diseñador y en el firmware):

- **Texto / Valor / Cadena**: fuente 5x7, avance de `6·escala` píxeles por carácter.
- **Valor**: `v` con `decimales` cifras decimales, relleno con espacios a la izquierda hasta `dígitos` caracteres, más el sufijo.
- **Barra**: contorno + relleno interior a 2 px del borde, proporcional a `(v − mín) / (máx − mín)`.
- **Medidor**: semicírculo superior de 61 puntos (tabla de senos ×1024 cada 3°), 5 marcas y aguja de radio `r − 4`.
- **Gráfico**: contorno + línea con las últimas `w − 2` muestras de la variable.
- **Menú**: filas de 9 px; la fila seleccionada se invierte; barra de desplazamiento si hay más ítems que filas. `destino = 0xFF` no cambia de pantalla y llama a `GUI_OnSelect()`.

## Protocolo serie (USART1, 115200 8N1)

Trama: `AA 55 cmd len payload[len] crc16` (CRC16 de `cmd, len, payload`). La respuesta usa `cmd | 0x80`.

| cmd | Nombre | Payload PC → CH32 | Respuesta |
|---|---|---|---|
| `01` | PING | — | `ver, flash_ok, u16 máx_paquete` |
| `10` | BEGIN | `u16 tamaño` | `estado` |
| `11` | DATA | `u16 offset, datos (≤ 240)` | `estado` |
| `12` | END | `u16 crc del paquete` | `estado` (activa el paquete y muestra la pantalla 0) |
| `20` | SHOW | `pantalla` | `estado` |
| `21` | SETVAL | `var, i32 valor` | `estado` |
| `22` | SETSTR | `str, char[]` | `estado` |
| `23` | KEY | `tecla` (1 arriba, 2 abajo, 3 OK, 4 atrás) | `estado` |
| `30` | SAVE | — (graba el paquete activo en la flash) | `estado` |
| `31` | LOAD | — (carga el paquete desde la flash) | `estado` |

Estados: 0 OK, 1 CRC incorrecto, 2 demasiado grande, 3 paquete inválido, 4 sin flash, 5 argumento inválido.

Los bytes que no forman una trama (por ejemplo, la salida de `printf`) se muestran como texto en la consola del diseñador.
