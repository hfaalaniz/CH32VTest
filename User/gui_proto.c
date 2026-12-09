/********************************************************************
 * gui_proto.c - Recepción de paquetes y comandos desde GlcdDesigner
 *
 * Trama: AA 55 cmd len payload[len] crcL crcH  (CRC16 de cmd..payload)
 * Respuesta: misma trama con cmd | 0x80.
 ********************************************************************/
#include "gui_proto.h"
#include "gui.h"
#include "gui_flash.h"
#include "gui_pack.h"
#include "st7920.h"
#include "ch32v30x.h"
#include <string.h>

#ifndef GUI_IRQ
#define GUI_IRQ __attribute__((interrupt("WCH-Interrupt-fast")))
#endif

#define RX_SIZE 2048   /* aguanta ~170 ms de datos mientras se refresca el LCD */

static volatile uint8_t  rx[RX_SIZE];
static volatile uint16_t rx_head, rx_tail;

static uint8_t  st, frame[256], flen, fpos;
static uint16_t up_size;       /* tamaño anunciado en BEGIN */
static uint8_t  uploading;
static uint32_t last_value;

void USART1_IRQHandler(void) GUI_IRQ;

void USART1_IRQHandler(void)
{
    if (USART_GetITStatus(USART1, USART_IT_RXNE) != RESET) {
        uint8_t b = (uint8_t)USART_ReceiveData(USART1);
        uint16_t n = (uint16_t)((rx_head + 1) % RX_SIZE);
        if (n != rx_tail) { rx[rx_head] = b; rx_head = n; }
    }
    if (USART_GetFlagStatus(USART1, USART_FLAG_ORE) != RESET)
        (void)USART_ReceiveData(USART1);          /* limpia overrun */
}

void GUI_ProtoInit(void)
{
    GPIO_InitTypeDef g = {0};
    USART_InitTypeDef u = {0};
    NVIC_InitTypeDef n = {0};

    RCC_APB2PeriphClockCmd(RCC_APB2Periph_GPIOA | RCC_APB2Periph_USART1, ENABLE);
    g.GPIO_Pin = GPIO_Pin_10;
    g.GPIO_Mode = GPIO_Mode_IN_FLOATING;
    GPIO_Init(GPIOA, &g);

    u.USART_BaudRate = 115200;
    u.USART_WordLength = USART_WordLength_8b;
    u.USART_StopBits = USART_StopBits_1;
    u.USART_Parity = USART_Parity_No;
    u.USART_HardwareFlowControl = USART_HardwareFlowControl_None;
    u.USART_Mode = USART_Mode_Tx | USART_Mode_Rx;
    USART_Init(USART1, &u);
    USART_ITConfig(USART1, USART_IT_RXNE, ENABLE);

    n.NVIC_IRQChannel = USART1_IRQn;
    n.NVIC_IRQChannelPreemptionPriority = 1;
    n.NVIC_IRQChannelSubPriority = 0;
    n.NVIC_IRQChannelCmd = ENABLE;
    NVIC_Init(&n);
    USART_Cmd(USART1, ENABLE);
}

uint32_t GUI_ProtoLastValue(void) { return last_value; }

/* ------------------------------------------------------------------ */
static void tx_byte(uint8_t b)
{
    while (USART_GetFlagStatus(USART1, USART_FLAG_TXE) == RESET) {}
    USART_SendData(USART1, b);
}

static void reply(uint8_t cmd, const uint8_t *p, uint8_t len)
{
    uint8_t hdr[2] = { (uint8_t)(cmd | 0x80), len };
    uint16_t crc = GUI_Crc16(hdr, 2, 0xFFFF);
    crc = GUI_Crc16(p, len, crc);
    tx_byte(0xAA); tx_byte(0x55); tx_byte(hdr[0]); tx_byte(len);
    for (uint8_t i = 0; i < len; i++) tx_byte(p[i]);
    tx_byte((uint8_t)crc); tx_byte((uint8_t)(crc >> 8));
}

static void status(uint8_t cmd, uint8_t s) { reply(cmd, &s, 1); }

static void lcd_message(const char *l1, const char *l2)
{
    ST7920_Clear();
    ST7920_Rect(0, 0, 128, 64, PX_ON);
    ST7920_Print(6, 20, l1, 1, PX_ON);
    ST7920_Print(6, 34, l2, 1, PX_ON);
    ST7920_Update();
}

static void fallback(void)
{
    GUI_SetPack(GUI_PACK, GUI_PACK_SIZE);   /* paquete compilado */
}

/* ------------------------------------------------------------------ */
static void handle(uint8_t cmd, const uint8_t *p, uint8_t len)
{
    uint8_t *ram = GUI_RamBuffer();

    switch (cmd) {
    case 0x01: {                                   /* PING */
        uint8_t r[4] = { GUI_PROTO_VERSION, W25Q_Present(), (uint8_t)GUI_PACK_MAX, (uint8_t)(GUI_PACK_MAX >> 8) };
        reply(cmd, r, 4);
        break;
    }
    case 0x10: {                                   /* BEGIN */
        if (len < 2) { status(cmd, GUI_ERR_ARG); break; }
        uint16_t size = (uint16_t)(p[0] | (p[1] << 8));
        if (size < 12 || size > GUI_PACK_MAX) { status(cmd, GUI_ERR_SIZE); break; }
        GUI_Lock(1);                               /* deja de leer el paquete activo */
        uploading = 1;
        up_size = size;
        memset(ram, 0, size);
        lcd_message("Recibiendo", "pantallas...");
        status(cmd, GUI_OK);
        break;
    }
    case 0x11: {                                   /* DATA */
        if (!uploading || len < 3) { status(cmd, GUI_ERR_ARG); break; }
        uint16_t off = (uint16_t)(p[0] | (p[1] << 8));
        uint8_t n = (uint8_t)(len - 2);
        if ((uint32_t)off + n > up_size) { status(cmd, GUI_ERR_SIZE); break; }
        memcpy(ram + off, p + 2, n);
        status(cmd, GUI_OK);
        break;
    }
    case 0x12: {                                   /* END */
        if (!uploading || len < 2) { status(cmd, GUI_ERR_ARG); break; }
        uploading = 0;
        uint16_t crc = (uint16_t)(p[0] | (p[1] << 8));
        uint8_t s = GUI_Crc16(ram, up_size, 0xFFFF) == crc ? GUI_SetPack(ram, up_size) : GUI_ERR_CRC;
        if (s != GUI_OK) fallback();
        status(cmd, s);
        break;
    }
    case 0x20:                                     /* SHOW */
        if (len < 1 || p[0] >= GUI_ScreenCount()) { status(cmd, GUI_ERR_ARG); break; }
        GUI_Show(p[0]);
        status(cmd, GUI_OK);
        break;
    case 0x21:                                     /* SETVAL */
        if (len < 5 || p[0] >= GUI_MAX_VARS) { status(cmd, GUI_ERR_ARG); break; }
        GUI_SetValue(p[0], (int32_t)((uint32_t)p[1] | ((uint32_t)p[2] << 8) | ((uint32_t)p[3] << 16) | ((uint32_t)p[4] << 24)));
        last_value = Tick_Ms();
        status(cmd, GUI_OK);
        break;
    case 0x22: {                                   /* SETSTR */
        char s[GUI_STR_LEN];
        if (len < 1 || p[0] >= GUI_MAX_STRS) { status(cmd, GUI_ERR_ARG); break; }
        uint8_t n = (uint8_t)(len - 1);
        if (n > GUI_STR_LEN - 1) n = GUI_STR_LEN - 1;
        memcpy(s, p + 1, n); s[n] = 0;
        GUI_SetString(p[0], s);
        last_value = Tick_Ms();
        status(cmd, GUI_OK);
        break;
    }
    case 0x23:                                     /* KEY */
        if (len < 1 || p[0] < 1 || p[0] > 4) { status(cmd, GUI_ERR_ARG); break; }
        GUI_Key((GuiKey_t)p[0]);
        status(cmd, GUI_OK);
        break;
    case 0x30: {                                   /* SAVE */
        if (!W25Q_Present()) { status(cmd, GUI_ERR_FLASH); break; }
        if (!GUI_Pack()) { status(cmd, GUI_ERR_PACK); break; }
        uint8_t cur = GUI_Current();
        GUI_Lock(1);
        lcd_message("Grabando en", "flash W25Q32...");
        uint8_t s = GUI_FlashSave(GUI_Pack(), GUI_PackSize());
        GUI_Lock(0);
        GUI_Show(cur);
        status(cmd, s);
        break;
    }
    case 0x31: {                                   /* LOAD */
        GUI_Lock(1);
        uint8_t s = GUI_FlashLoad();
        if (s != GUI_OK) fallback();
        GUI_Lock(0);
        status(cmd, s);
        break;
    }
    default:
        status(cmd, GUI_ERR_ARG);
        break;
    }
}

void GUI_ProtoTask(void)
{
    while (rx_tail != rx_head) {
        uint8_t b = rx[rx_tail];
        rx_tail = (uint16_t)((rx_tail + 1) % RX_SIZE);

        switch (st) {
        case 0: if (b == 0xAA) st = 1; break;
        case 1: st = (b == 0x55) ? 2 : (b == 0xAA ? 1 : 0); break;
        case 2: frame[0] = b; st = 3; break;                     /* cmd */
        case 3:                                                    /* len */
            if (b > 250) { st = 0; break; }
            frame[1] = b; flen = b; fpos = 0;
            st = flen ? 4 : 5;
            break;
        case 4:                                                    /* payload */
            frame[2 + fpos++] = b;
            if (fpos >= flen) st = 5;
            break;
        case 5: frame[2 + flen] = b; st = 6; break;                /* crcL */
        case 6: {                                                  /* crcH */
            uint16_t got = (uint16_t)(frame[2 + flen] | (b << 8));
            st = 0;
            if (GUI_Crc16(frame, 2u + flen, 0xFFFF) == got) handle(frame[0], frame + 2, flen);
            else status(frame[0], GUI_ERR_CRC);
            break;
        }
        }
    }
}
