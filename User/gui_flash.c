/********************************************************************
 * gui_flash.c - Driver W25Q32 por SPI de software + guardado de paquetes
 ********************************************************************/
#include "gui_flash.h"
#include "gui.h"
#include "ch32v30x.h"

static uint8_t present;

#define CS_H()    (FLASH_PORT_CS->BSHR = FLASH_PIN_CS)
#define CS_L()    (FLASH_PORT_CS->BCR  = FLASH_PIN_CS)
#define SCK_H()   (FLASH_PORT_SCK->BSHR = FLASH_PIN_SCK)
#define SCK_L()   (FLASH_PORT_SCK->BCR  = FLASH_PIN_SCK)
#define MOSI_H()  (FLASH_PORT_MOSI->BSHR = FLASH_PIN_MOSI)
#define MOSI_L()  (FLASH_PORT_MOSI->BCR  = FLASH_PIN_MOSI)
#define MISO()    ((FLASH_PORT_MISO->INDR & FLASH_PIN_MISO) != 0)

static uint8_t xfer(uint8_t b)          /* SPI modo 0, MSB primero */
{
    uint8_t r = 0;
    for (uint8_t i = 0; i < 8; i++) {
        (b & 0x80) ? MOSI_H() : MOSI_L();
        b <<= 1;
        SCK_H();
        r = (uint8_t)((r << 1) | MISO());
        SCK_L();
    }
    return r;
}

static void addr24(uint32_t a) { xfer((uint8_t)(a >> 16)); xfer((uint8_t)(a >> 8)); xfer((uint8_t)a); }

static void wait_busy(void)
{
    CS_L();
    xfer(0x05);                                   /* leer estado 1 */
    for (uint32_t i = 0; i < 4000000UL && (xfer(0xFF) & 0x01); i++) {}
    CS_H();
}

static void write_enable(void) { CS_L(); xfer(0x06); CS_H(); }

uint32_t W25Q_Init(void)
{
    GPIO_InitTypeDef g = {0};
    RCC_APB2PeriphClockCmd(FLASH_RCC, ENABLE);
    g.GPIO_Speed = GPIO_Speed_50MHz;
    g.GPIO_Mode = GPIO_Mode_Out_PP;
    g.GPIO_Pin = FLASH_PIN_CS;   GPIO_Init(FLASH_PORT_CS, &g);
    g.GPIO_Pin = FLASH_PIN_SCK;  GPIO_Init(FLASH_PORT_SCK, &g);
    g.GPIO_Pin = FLASH_PIN_MOSI; GPIO_Init(FLASH_PORT_MOSI, &g);
    g.GPIO_Mode = GPIO_Mode_IPU;
    g.GPIO_Pin = FLASH_PIN_MISO; GPIO_Init(FLASH_PORT_MISO, &g);
    CS_H(); SCK_L();

    CS_L(); xfer(0xAB); CS_H();                   /* despertar (release power-down) */
    for (volatile uint16_t i = 0; i < 2000; i++) {}

    CS_L();
    xfer(0x9F);
    uint32_t id = (uint32_t)xfer(0xFF) << 16;
    id |= (uint32_t)xfer(0xFF) << 8;
    id |= xfer(0xFF);
    CS_H();

    uint8_t mf = (uint8_t)(id >> 16);
    present = (mf != 0x00 && mf != 0xFF);
    return present ? id : 0;
}

uint8_t W25Q_Present(void) { return present; }

void W25Q_Read(uint32_t addr, uint8_t *buf, uint32_t len)
{
    CS_L();
    xfer(0x03);
    addr24(addr);
    while (len--) *buf++ = xfer(0xFF);
    CS_H();
}

void W25Q_EraseSector(uint32_t addr)
{
    write_enable();
    CS_L(); xfer(0x20); addr24(addr); CS_H();
    wait_busy();
}

void W25Q_Write(uint32_t addr, const uint8_t *buf, uint32_t len)
{
    while (len) {
        uint32_t room = 256 - (addr & 0xFF);      /* no cruzar páginas de 256 */
        uint32_t n = len < room ? len : room;
        write_enable();
        CS_L();
        xfer(0x02);
        addr24(addr);
        for (uint32_t i = 0; i < n; i++) xfer(buf[i]);
        CS_H();
        wait_busy();
        addr += n; buf += n; len -= n;
    }
}

/* ------------------------------------------------------------------ */
uint8_t GUI_FlashSave(const uint8_t *pack, uint16_t len)
{
    if (!present) return GUI_ERR_FLASH;
    for (uint32_t a = 0; a < len; a += 4096) W25Q_EraseSector(GUI_FLASH_ADDR + a);
    W25Q_Write(GUI_FLASH_ADDR, pack, len);

    /* verificación: CRC de lo leído */
    uint8_t chunk[64];
    uint16_t crc = 0xFFFF;
    for (uint32_t a = 0; a < len; a += sizeof(chunk)) {
        uint32_t n = (len - a) < sizeof(chunk) ? (len - a) : sizeof(chunk);
        W25Q_Read(GUI_FLASH_ADDR + a, chunk, n);
        crc = GUI_Crc16(chunk, n, crc);
    }
    return crc == GUI_Crc16(pack, len, 0xFFFF) ? GUI_OK : GUI_ERR_FLASH;
}

uint8_t GUI_FlashLoad(void)
{
    if (!present) return GUI_ERR_FLASH;
    uint8_t hdr[10];
    W25Q_Read(GUI_FLASH_ADDR, hdr, sizeof(hdr));
    if (hdr[0] != 'G' || hdr[1] != 'P') return GUI_ERR_PACK;
    uint16_t size = (uint16_t)(hdr[6] | (hdr[7] << 8));
    if (size < 12 || size > GUI_PACK_MAX) return GUI_ERR_SIZE;
    uint8_t *ram = GUI_RamBuffer();
    W25Q_Read(GUI_FLASH_ADDR, ram, size);
    return GUI_SetPack(ram, size);
}
