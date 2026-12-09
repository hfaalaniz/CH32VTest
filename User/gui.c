/********************************************************************
 * gui.c - Intérprete de paquetes de pantallas para GLCD ST7920 128x64
 *
 * El dibujo replica exactamente el renderizador de GlcdDesigner
 * (Glcd.Core/Model.cs): lo que ves en la PC es lo que sale en el LCD.
 ********************************************************************/
#include "gui.h"
#include "st7920.h"
#include <string.h>

/* ------------------------------------------------------------------ */
/* Estado                                                              */
/* ------------------------------------------------------------------ */
static uint8_t        ram_pack[GUI_PACK_MAX];
static const uint8_t *pack;
static uint16_t       pack_size;
static uint8_t        screen_count;
static uint8_t        cur;
static uint8_t        locked;
static uint8_t        dirty;
static uint32_t       last_draw;

static int32_t vals[GUI_MAX_VARS];
static char    strs[GUI_MAX_STRS][GUI_STR_LEN];

/* menú navegable de la pantalla actual (el primero que aparece) */
static uint8_t menu_sel, menu_top;

/* historial de gráficos */
typedef struct { uint8_t var; uint8_t count; uint8_t head; int32_t buf[GUI_CHART_LEN]; } Chart_t;
static Chart_t charts[GUI_MAX_CHARTS];
static uint8_t chart_n;

/* tablas x1024 cada 3 grados (iguales a Trig en Glcd.Core) */
static const int16_t COS_T[61] = {
    1024,1023,1018,1011,1002,989,974,956,935,912,887,859,828,796,761,724,685,644,602,558,512,465,416,367,316,265,213,160,107,54,0,
    -54,-107,-160,-213,-265,-316,-367,-416,-465,-512,-558,-602,-644,-685,-724,-761,-796,-828,-859,-887,-912,-935,-956,-974,-989,-1002,-1011,-1018,-1023,-1024 };
static const int16_t SIN_T[61] = {
    0,54,107,160,213,265,316,367,416,465,512,558,602,644,685,724,761,796,828,859,887,912,935,956,974,989,1002,1011,1018,1023,1024,
    1023,1018,1011,1002,989,974,956,935,912,887,859,828,796,761,724,685,644,602,558,512,465,416,367,316,265,213,160,107,54,0 };

/* ------------------------------------------------------------------ */
/* Utilidades                                                          */
/* ------------------------------------------------------------------ */
static inline uint16_t rd16(const uint8_t *p) { return (uint16_t)(p[0] | (p[1] << 8)); }
static inline int16_t  rds16(const uint8_t *p) { return (int16_t)rd16(p); }

static int16_t tscale(int16_t r, int16_t t)
{
    int32_t a = (int32_t)r * t;
    return (int16_t)(a >= 0 ? (a + 512) / 1024 : -((-a + 512) / 1024));
}

uint16_t GUI_Crc16(const uint8_t *p, uint32_t n, uint16_t crc)
{
    while (n--) {
        crc ^= (uint16_t)(*p++) << 8;
        for (uint8_t i = 0; i < 8; i++)
            crc = (crc & 0x8000) ? (uint16_t)((crc << 1) ^ 0x1021) : (uint16_t)(crc << 1);
    }
    return crc;
}

static const uint8_t *screen_ptr(uint8_t i)
{
    if (!pack || i >= screen_count) return 0;
    return pack + rd16(pack + 10 + 2 * i);
}

static void text(int16_t x, int16_t y, const uint8_t *s, uint8_t n, uint8_t scale, PxMode_t m)
{
    if (scale == 0) scale = 1;
    while (n--) { ST7920_Char(x, y, (char)*s++, scale, m); x += 6 * scale; }
}

/* Formatea v con 'dec' decimales y lo rellena a 'digits' caracteres */
static uint8_t fmt_value(char *out, int32_t v, uint8_t dec, uint8_t digits)
{
    char tmp[24];
    uint8_t n = 0;
    uint32_t u = v < 0 ? (uint32_t)(-(int64_t)v) : (uint32_t)v;
    uint32_t p = 1;
    for (uint8_t i = 0; i < dec; i++) p *= 10;
    uint32_t ip = u / p, fp = u % p;

    for (uint8_t i = 0; i < dec; i++) { tmp[n++] = (char)('0' + fp % 10); fp /= 10; }
    if (dec) tmp[n++] = '.';
    do { tmp[n++] = (char)('0' + ip % 10); ip /= 10; } while (ip);
    if (v < 0) tmp[n++] = '-';

    uint8_t len = 0;
    while (len + n < digits && len < 12) out[len++] = ' ';
    while (n) out[len++] = tmp[--n];
    return len;
}

static int64_t clamp_rel(int32_t v, int16_t mn, int16_t mx)
{
    int32_t hi = mx < mn ? mn : mx;
    if (v < mn) v = mn;
    if (v > hi) v = hi;
    return (int64_t)v - mn;
}

static int32_t range_of(int16_t mn, int16_t mx)
{
    int32_t r = (int32_t)mx - mn;
    return r <= 0 ? 1 : r;
}

/* ------------------------------------------------------------------ */
/* Paquete                                                             */
/* ------------------------------------------------------------------ */
void GUI_Init(void)
{
    pack = 0; pack_size = 0; screen_count = 0; cur = 0;
    memset(vals, 0, sizeof(vals));
    memset(strs, 0, sizeof(strs));
    chart_n = 0;
}

uint8_t *GUI_RamBuffer(void)    { return ram_pack; }
const uint8_t *GUI_Pack(void)   { return pack; }
uint16_t GUI_PackSize(void)     { return pack_size; }
uint8_t GUI_Current(void)       { return cur; }
uint8_t GUI_ScreenCount(void)   { return screen_count; }
void GUI_Invalidate(void)       { dirty = 1; }

void GUI_Lock(uint8_t on)
{
    locked = on;
    if (!on) dirty = 1;
}

uint8_t GUI_Validate(const uint8_t *p, uint32_t len)
{
    if (len < 12 || p[0] != 'G' || p[1] != 'P' || p[2] != 1) return GUI_ERR_PACK;
    uint16_t total = rd16(p + 6);
    if (total > len || total > GUI_PACK_MAX || p[3] == 0) return GUI_ERR_SIZE;
    if (GUI_Crc16(p + 10, total - 10u, 0xFFFF) != rd16(p + 8)) return GUI_ERR_CRC;
    for (uint8_t i = 0; i < p[3]; i++) {
        uint16_t off = rd16(p + 10 + 2 * i);
        if (off + 6u > total || p[off] != 'S' || off + rd16(p + off + 4) > total) return GUI_ERR_PACK;
    }
    return GUI_OK;
}

static void setup_charts(void)
{
    chart_n = 0;
    for (uint8_t s = 0; s < screen_count; s++) {
        const uint8_t *sp = screen_ptr(s);
        const uint8_t *e = sp + 6;
        for (uint8_t k = 0; k < sp[3]; k++) {
            uint16_t len = rd16(e + 2);
            if (e[0] == 9) {
                uint8_t var = e[4], found = 0;
                for (uint8_t c = 0; c < chart_n; c++) if (charts[c].var == var) found = 1;
                if (!found && chart_n < GUI_MAX_CHARTS) {
                    charts[chart_n].var = var; charts[chart_n].count = 0; charts[chart_n].head = 0;
                    chart_n++;
                }
            }
            e += 4 + len;
        }
    }
}

uint8_t GUI_SetPack(const uint8_t *p, uint32_t len)
{
    uint8_t st = GUI_Validate(p, len);
    if (st != GUI_OK) return st;
    pack = p;
    pack_size = rd16(p + 6);
    screen_count = p[3];
    setup_charts();
    locked = 0;
    GUI_Show(0);
    return GUI_OK;
}

/* ------------------------------------------------------------------ */
/* Pantallas y teclas                                                  */
/* ------------------------------------------------------------------ */
static const uint8_t *find_menu(const uint8_t *sp)
{
    const uint8_t *e = sp + 6;
    for (uint8_t k = 0; k < sp[3]; k++) {
        if (e[0] == 10) return e;
        e += 4 + rd16(e + 2);
    }
    return 0;
}

void GUI_Show(uint8_t screen)
{
    if (!pack || screen >= screen_count) return;
    cur = screen;
    menu_sel = menu_top = 0;
    dirty = 1;
    GUI_OnScreen(screen);
}

void GUI_Key(GuiKey_t k)
{
    if (!pack || locked) return;
    const uint8_t *sp = screen_ptr(cur);
    const uint8_t *m = find_menu(sp);

    if (m && m[8] > 0 && (k == GUI_KEY_UP || k == GUI_KEY_DOWN)) {
        uint8_t count = m[8], rows = m[7];
        if (k == GUI_KEY_DOWN && menu_sel + 1 < count) menu_sel++;
        if (k == GUI_KEY_UP && menu_sel > 0) menu_sel--;
        if (menu_sel < menu_top) menu_top = menu_sel;
        if (menu_sel >= menu_top + rows) menu_top = menu_sel - rows + 1;
        dirty = 1;
    }
    else if (m && m[8] > 0 && k == GUI_KEY_OK) {
        const uint8_t *it = m + 9;
        for (uint8_t i = 0; i < menu_sel; i++) it += 2 + it[1];
        uint8_t target = it[0];
        if (target != 0xFF && target < screen_count) GUI_Show(target);
        else GUI_OnSelect(cur, menu_sel);
    }
    else if (k == GUI_KEY_BACK && sp[2] != 0xFF) {
        GUI_Show(sp[2]);
    }
}

/* ------------------------------------------------------------------ */
/* Datos                                                               */
/* ------------------------------------------------------------------ */
static uint8_t screen_uses(uint8_t type_mask_str, uint8_t id)
{
    const uint8_t *sp = screen_ptr(cur);
    if (!sp) return 0;
    const uint8_t *e = sp + 6;
    for (uint8_t k = 0; k < sp[3]; k++) {
        uint8_t t = e[0];
        if (type_mask_str ? (t == 11 && e[4] == id) : ((t >= 6 && t <= 9) && e[4] == id)) return 1;
        e += 4 + rd16(e + 2);
    }
    return 0;
}

void GUI_ChartPush(uint8_t id, int32_t v)
{
    for (uint8_t c = 0; c < chart_n; c++) {
        if (charts[c].var != id) continue;
        charts[c].buf[charts[c].head] = v;
        charts[c].head = (uint8_t)((charts[c].head + 1) % GUI_CHART_LEN);
        if (charts[c].count < GUI_CHART_LEN) charts[c].count++;
    }
}

void GUI_SetValue(uint8_t id, int32_t v)
{
    if (id >= GUI_MAX_VARS) return;
    GUI_ChartPush(id, v);
    if (vals[id] == v && !screen_uses(0, id)) return;
    vals[id] = v;
    if (!locked && screen_uses(0, id)) dirty = 1;
}

int32_t GUI_GetValue(uint8_t id) { return id < GUI_MAX_VARS ? vals[id] : 0; }

void GUI_SetString(uint8_t id, const char *s)
{
    if (id >= GUI_MAX_STRS) return;
    if (strncmp(strs[id], s, GUI_STR_LEN - 1) == 0) return;
    strncpy(strs[id], s, GUI_STR_LEN - 1);
    strs[id][GUI_STR_LEN - 1] = 0;
    if (!locked && screen_uses(1, id)) dirty = 1;
}

/* ------------------------------------------------------------------ */
/* Dibujo de cada elemento                                             */
/* ------------------------------------------------------------------ */
static void draw_bitmap(const uint8_t *p, PxMode_t m)
{
    uint8_t x = p[0], y = p[1], w = p[2], h = p[3], opaque = p[4];
    const uint8_t *d = p + 5;
    uint8_t bpr = (uint8_t)((w + 7) / 8);
    PxMode_t off = (m == PX_OFF) ? PX_ON : PX_OFF;
    for (uint8_t j = 0; j < h; j++)
        for (uint8_t i = 0; i < w; i++) {
            if (d[j * bpr + (i >> 3)] & (0x80 >> (i & 7))) ST7920_Pixel(x + i, y + j, m);
            else if (opaque) ST7920_Pixel(x + i, y + j, off);
        }
}

static void draw_value(const uint8_t *p, PxMode_t m)
{
    char buf[40];
    uint8_t var = p[0];
    int32_t v = var < GUI_MAX_VARS ? vals[var] : 0;
    uint8_t n = fmt_value(buf, v, p[5], p[4]);
    uint8_t sl = p[6];
    for (uint8_t i = 0; i < sl && n < sizeof(buf); i++) buf[n++] = (char)p[7 + i];
    text(p[1], p[2], (const uint8_t *)buf, n, p[3], m);
}

static void draw_bar(const uint8_t *p, PxMode_t m)
{
    uint8_t var = p[0];
    int16_t x = p[1], y = p[2], w = p[3], h = p[4];
    int16_t mn = rds16(p + 5), mx = rds16(p + 7);
    int32_t v = var < GUI_MAX_VARS ? vals[var] : 0;
    int64_t rel = clamp_rel(v, mn, mx), range = range_of(mn, mx);
    ST7920_Rect(x, y, w, h, m);
    if (p[9]) {
        int16_t fh = (int16_t)((h - 4) * rel / range);
        ST7920_FillRect(x + 2, y + h - 2 - fh, w - 4, fh, m);
    } else {
        int16_t fw = (int16_t)((w - 4) * rel / range);
        ST7920_FillRect(x + 2, y + 2, fw, h - 4, m);
    }
}

static void draw_gauge(const uint8_t *p, PxMode_t m)
{
    uint8_t var = p[0];
    int16_t xc = p[1], yc = p[2], r = p[3];
    int16_t mn = rds16(p + 4), mx = rds16(p + 6);
    for (uint8_t k = 0; k < 60; k++)
        ST7920_Line(xc + tscale(r, COS_T[k]), yc - tscale(r, SIN_T[k]),
                    xc + tscale(r, COS_T[k + 1]), yc - tscale(r, SIN_T[k + 1]), m);
    for (uint8_t k = 0; k <= 60; k += 15)
        ST7920_Line(xc + tscale(r - 3, COS_T[k]), yc - tscale(r - 3, SIN_T[k]),
                    xc + tscale(r, COS_T[k]), yc - tscale(r, SIN_T[k]), m);
    int32_t v = var < GUI_MAX_VARS ? vals[var] : 0;
    int64_t rel = clamp_rel(v, mn, mx), range = range_of(mn, mx);
    uint8_t n = (uint8_t)(60 - (int32_t)(60 * rel / range));
    ST7920_Line(xc, yc, xc + tscale(r - 4, COS_T[n]), yc - tscale(r - 4, SIN_T[n]), m);
    ST7920_FillCircle(xc, yc, 2, m);
}

static void draw_chart(const uint8_t *p, PxMode_t m)
{
    uint8_t var = p[0];
    int16_t x = p[1], y = p[2], w = p[3], h = p[4];
    int16_t mn = rds16(p + 5), mx = rds16(p + 7);
    ST7920_Rect(x, y, w, h, m);
    Chart_t *c = 0;
    for (uint8_t i = 0; i < chart_n; i++) if (charts[i].var == var) c = &charts[i];
    if (!c) return;
    int16_t n = c->count < w - 2 ? c->count : w - 2;
    int64_t range = range_of(mn, mx);
    int16_t px = 0, py = 0;
    for (int16_t i = 0; i < n; i++) {
        /* muestra i de las n más recientes, de la más vieja a la más nueva */
        int16_t idx = (int16_t)((c->head - n + i + GUI_CHART_LEN) % GUI_CHART_LEN);
        int64_t rel = clamp_rel(c->buf[idx], mn, mx);
        int16_t sx = x + 1 + i, sy = (int16_t)(y + h - 2 - (h - 3) * rel / range);
        if (i == 0) ST7920_Pixel(sx, sy, m); else ST7920_Line(px, py, sx, sy, m);
        px = sx; py = sy;
    }
}

static void draw_menu(const uint8_t *p, PxMode_t m, uint8_t is_active)
{
    int16_t x = p[0], y = p[1], w = p[2];
    uint8_t rows = p[3], count = p[4];
    uint8_t sel = is_active ? menu_sel : 0, top = is_active ? menu_top : 0;
    uint8_t scroll = count > rows;
    int16_t tw = w - (scroll ? 3 : 0);
    int16_t maxc = (tw - 3) / 6;
    if (maxc < 0) maxc = 0;

    const uint8_t *it = p + 5;
    for (uint8_t i = 0; i < top && i < count; i++) it += 2 + it[1];
    for (uint8_t r = 0; r < rows; r++) {
        uint8_t idx = top + r;
        if (idx >= count) break;
        int16_t ty = y + r * 9;
        uint8_t n = it[1] < maxc ? it[1] : (uint8_t)maxc;
        text(x + 2, ty + 1, it + 2, n, 1, m);
        if (idx == sel) ST7920_FillRect(x, ty, tw, 9, PX_XOR);
        it += 2 + it[1];
    }
    if (scroll) {
        int16_t h = rows * 9;
        ST7920_VLine(x + w - 1, y, h, m);
        int16_t th = (int16_t)(h * rows / count);
        if (th < 3) th = 3;
        int16_t ty = y + (h - th) * top / (count - rows);
        ST7920_FillRect(x + w - 2, ty, 2, th, m);
    }
}

void GUI_Draw(void)
{
    ST7920_Clear();
    const uint8_t *sp = screen_ptr(cur);
    if (!sp) { ST7920_Print(4, 28, "Sin pantallas", 1, PX_ON); return; }

    const uint8_t *e = sp + 6;
    const uint8_t *active_menu = find_menu(sp);
    for (uint8_t k = 0; k < sp[3]; k++) {
        uint8_t t = e[0];
        PxMode_t m = (PxMode_t)e[1];
        uint16_t len = rd16(e + 2);
        const uint8_t *p = e + 4;
        switch (t) {
        case 1: text(p[0], p[1], p + 4, p[3], p[2], m); break;
        case 2: ST7920_Line(p[0], p[1], p[2], p[3], m); break;
        case 3: if (p[4]) ST7920_FillRect(p[0], p[1], p[2], p[3], m); else ST7920_Rect(p[0], p[1], p[2], p[3], m); break;
        case 4: if (p[3]) ST7920_FillCircle(p[0], p[1], p[2], m); else ST7920_Circle(p[0], p[1], p[2], m); break;
        case 5: draw_bitmap(p, m); break;
        case 6: draw_value(p, m); break;
        case 7: draw_bar(p, m); break;
        case 8: draw_gauge(p, m); break;
        case 9: draw_chart(p, m); break;
        case 10: draw_menu(p, m, e == active_menu); break;
        case 11: {
            uint8_t id = p[0], n = 0;
            const char *s = id < GUI_MAX_STRS ? strs[id] : "";
            while (s[n] && n < p[4]) n++;
            text(p[1], p[2], (const uint8_t *)s, n, p[3], m);
            break;
        }
        default: break;   /* tipo desconocido: se salta */
        }
        e += 4 + len;
    }
    if (sp[1] & 1) ST7920_Invert();
}

void GUI_Task(void)
{
    if (!dirty || locked || !pack) return;
    uint32_t now = Tick_Ms();
    if (now - last_draw < GUI_MIN_REFRESH_MS) return;
    last_draw = now;
    dirty = 0;
    GUI_Draw();
    ST7920_Update();
}

/* Eventos por defecto: redefinilos en main.c si los necesitás */
__attribute__((weak)) void GUI_OnSelect(uint8_t screen, uint8_t item) { (void)screen; (void)item; }
__attribute__((weak)) void GUI_OnScreen(uint8_t screen) { (void)screen; }
