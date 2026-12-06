// DelogoHD互換フィルタ（自前実装・Linux用）
//
// LGD（ロゴデータ）に記録された各ピクセルの不透明度とロゴ色から、
// 放送時に合成された透過ロゴを逆算して除去する。Windows版が使う
// DelogoHD.dll と同じスクリプト関数 DelogoHD(logofile,start,end,fadein,fadeout)
// を提供し、Core のスクリプト生成をそのまま使えるようにする。
//
// 合成モデル（チャンネルごと）: 出力 = ロゴ色 * dp + 背景 * (1 - dp)
// 逆算: 背景 = (出力 - ロゴ色 * dp) / (1 - dp)
// LGDの値域: dp 0..1000、Y 0..4096（制限レンジ16..235に対応）、
// Cb/Cr -2048..2048（制限レンジ中心128・振幅112に対応）。
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <math.h>
#include "avisynth_c.h"

typedef struct {
    short dp_y, y, dp_cb, cb, dp_cr, cr;
} LogoPixel;

typedef struct {
    int x, y, w, h;
    LogoPixel *pixels;
    int start, end, fadein, fadeout;
} DelogoData;

static short read_short_le(const unsigned char *p) {
    return (short)(p[0] | (p[1] << 8));
}

// LGD v0.1 / v0.2 を読む。成功したら0、失敗したらエラーメッセージを返す。
static const char *load_logo(const char *path, DelogoData *d) {
    FILE *f = fopen(path, "rb");
    if (!f) return "DelogoHD: ロゴファイルを開けません";
    unsigned char header[544];
    size_t got = fread(header, 1, sizeof(header), f);
    int v2;
    if (got >= 28 && memcmp(header, "<logo data file ver0.2>", 23) == 0) v2 = 1;
    else if (got >= 28 && memcmp(header, "<logo data file ver0.1>", 23) == 0) v2 = 0;
    else { fclose(f); return "DelogoHD: LGD v0.1/v0.2 のロゴファイルを指定してください"; }
    if (got < 32 || header[28] != 0 || header[29] != 0 || header[30] != 0 || header[31] != 1) {
        fclose(f); return "DelogoHD: 複数ロゴのLGDには対応していません";
    }
    int name_len = v2 ? 256 : 32;
    const unsigned char *p = header + 32 + name_len;
    if (got < (size_t)(32 + name_len + 16)) { fclose(f); return "DelogoHD: ロゴファイルが壊れています"; }
    d->x = read_short_le(p);
    d->y = read_short_le(p + 2);
    d->h = read_short_le(p + 4);
    d->w = read_short_le(p + 6);
    if (d->w <= 0 || d->h <= 0 || (long)d->w * d->h > 10000000L) {
        fclose(f); return "DelogoHD: ロゴの大きさが不正です";
    }
    long offset = v2 ? 544 : 80;
    long count = (long)d->w * d->h;
    d->pixels = (LogoPixel *)malloc(count * sizeof(LogoPixel));
    if (!d->pixels) { fclose(f); return "DelogoHD: メモリを確保できません"; }
    if (fseek(f, offset, SEEK_SET) != 0) { fclose(f); return "DelogoHD: ロゴファイルが壊れています"; }
    unsigned char *raw = (unsigned char *)malloc(count * 12);
    if (!raw) { fclose(f); return "DelogoHD: メモリを確保できません"; }
    if (fread(raw, 1, count * 12, f) != (size_t)(count * 12)) {
        free(raw); fclose(f); return "DelogoHD: ロゴファイルが壊れています";
    }
    fclose(f);
    for (long i = 0; i < count; i++) {
        const unsigned char *q = raw + i * 12;
        d->pixels[i].dp_y = read_short_le(q);
        d->pixels[i].y = read_short_le(q + 2);
        d->pixels[i].dp_cb = read_short_le(q + 4);
        d->pixels[i].cb = read_short_le(q + 6);
        d->pixels[i].dp_cr = read_short_le(q + 8);
        d->pixels[i].cr = read_short_le(q + 10);
    }
    free(raw);
    return NULL;
}

static double fade_factor(const DelogoData *d, int n) {
    if (n < d->start || n > d->end) return 0.0;
    double f = 1.0;
    if (d->fadein > 0 && n < d->start + d->fadein)
        f = (double)(n - d->start + 1) / (double)(d->fadein + 1);
    if (d->fadeout > 0 && n > d->end - d->fadeout) {
        double g = (double)(d->end - n + 1) / (double)(d->fadeout + 1);
        if (g < f) f = g;
    }
    return f;
}

// 1サンプルの逆算。dpは0..1（フェード適用済み）、logoは8bitスケールのロゴ色。
static int invert(int src, double logo, double dp) {
    if (dp < 0.001) return src;
    if (dp > 0.995) dp = 0.995;
    double bg = (src - logo * dp) / (1.0 - dp);
    long v = lround(bg);
    if (v < 0) v = 0;
    if (v > 255) v = 255;
    return (int)v;
}

static void apply_luma(BYTE *ptr, int pitch, int width, int height,
                       const DelogoData *d, double factor) {
    int x0 = d->x < 0 ? 0 : d->x;
    int y0 = d->y < 0 ? 0 : d->y;
    int x1 = d->x + d->w > width ? width : d->x + d->w;
    int y1 = d->y + d->h > height ? height : d->y + d->h;
    for (int yy = y0; yy < y1; yy++) {
        BYTE *row = ptr + (size_t)yy * pitch;
        const LogoPixel *lp = d->pixels + (size_t)(yy - d->y) * d->w;
        for (int xx = x0; xx < x1; xx++) {
            const LogoPixel *px = lp + (xx - d->x);
            double dp = px->dp_y * (factor / 1000.0);
            if (dp < 0.001) continue;
            double logo = px->y * (219.0 / 4096.0) + 16.0;
            row[xx] = (BYTE)invert(row[xx], logo, dp);
        }
    }
}

// 色差プレーン（サブサンプリング比 subx × suby）へ適用する。
// 1色差サンプルが覆う輝度ブロック全体で不透明度とロゴ色を集約してから逆算する。
static void apply_chroma(BYTE *ptr, int pitch, int cwidth, int cheight,
                         const DelogoData *d, double factor, int subx, int suby, int is_cr) {
    // ロゴ矩形と重なる色差サンプルの範囲
    int cx0 = d->x / subx; if (cx0 < 0) cx0 = 0;
    int cy0 = d->y / suby; if (cy0 < 0) cy0 = 0;
    int cx1 = (d->x + d->w + subx - 1) / subx; if (cx1 > cwidth) cx1 = cwidth;
    int cy1 = (d->y + d->h + suby - 1) / suby; if (cy1 > cheight) cy1 = cheight;
    for (int cy = cy0; cy < cy1; cy++) {
        BYTE *row = ptr + (size_t)cy * pitch;
        for (int cx = cx0; cx < cx1; cx++) {
            double dp_sum = 0.0, weighted = 0.0;
            int block = subx * suby;
            for (int by = 0; by < suby; by++) {
                int ly = cy * suby + by - d->y;
                for (int bx = 0; bx < subx; bx++) {
                    int lx = cx * subx + bx - d->x;
                    if (lx < 0 || ly < 0 || lx >= d->w || ly >= d->h) continue;
                    const LogoPixel *px = d->pixels + (size_t)ly * d->w + lx;
                    double dp = (is_cr ? px->dp_cr : px->dp_cb) / 1000.0;
                    double logo = (is_cr ? px->cr : px->cb) * (112.0 / 2048.0) + 128.0;
                    dp_sum += dp;
                    weighted += logo * dp;
                }
            }
            if (dp_sum <= 0.0) continue;
            double dp = dp_sum / block * factor;
            double logo = weighted / dp_sum;
            row[cx] = (BYTE)invert(row[cx], logo, dp);
        }
    }
}

static AVS_VideoFrame *AVSC_CC delogo_get_frame(AVS_FilterInfo *fi, int n) {
    DelogoData *d = (DelogoData *)fi->user_data;
    AVS_VideoFrame *frame = avs_get_frame(fi->child, n);
    if (!frame) return NULL;
    double factor = fade_factor(d, n);
    if (factor <= 0.0) return frame;
    if (avs_make_writable(fi->env, &frame) != 0) return frame;
    const AVS_VideoInfo *vi = &fi->vi;
    if (avs_is_yuy2(vi)) {
        // パックド4:2:2。輝度は2ピクセルごとに色差を共有する。
        BYTE *ptr = avs_get_write_ptr_p(frame, 0);
        int pitch = avs_get_pitch_p(frame, 0);
        int x0 = d->x < 0 ? 0 : d->x;
        int y0 = d->y < 0 ? 0 : d->y;
        int x1 = d->x + d->w > vi->width ? vi->width : d->x + d->w;
        int y1 = d->y + d->h > vi->height ? vi->height : d->y + d->h;
        for (int yy = y0; yy < y1; yy++) {
            BYTE *row = ptr + (size_t)yy * pitch;
            const LogoPixel *lp = d->pixels + (size_t)(yy - d->y) * d->w;
            for (int xx = x0; xx < x1; xx++) {
                const LogoPixel *px = lp + (xx - d->x);
                double dp = px->dp_y * (factor / 1000.0);
                if (dp >= 0.001) {
                    double logo = px->y * (219.0 / 4096.0) + 16.0;
                    row[xx * 2] = (BYTE)invert(row[xx * 2], logo, dp);
                }
            }
            // 色差（水平ペアで集約）
            for (int cx = x0 / 2; cx * 2 < x1; cx++) {
                double dp_cb = 0, w_cb = 0, dp_cr = 0, w_cr = 0;
                for (int bx = 0; bx < 2; bx++) {
                    int lx = cx * 2 + bx - d->x;
                    if (lx < 0 || lx >= d->w) continue;
                    const LogoPixel *px = lp + lx;
                    double dcb = px->dp_cb / 1000.0, dcr = px->dp_cr / 1000.0;
                    dp_cb += dcb; w_cb += (px->cb * (112.0 / 2048.0) + 128.0) * dcb;
                    dp_cr += dcr; w_cr += (px->cr * (112.0 / 2048.0) + 128.0) * dcr;
                }
                if (dp_cb > 0) row[cx * 4 + 1] = (BYTE)invert(row[cx * 4 + 1], w_cb / dp_cb, dp_cb / 2 * factor);
                if (dp_cr > 0) row[cx * 4 + 3] = (BYTE)invert(row[cx * 4 + 3], w_cr / dp_cr, dp_cr / 2 * factor);
            }
        }
        return frame;
    }
    // プレーナー形式
    int subx = 1, suby = 1;
    if (avs_is_yv12(vi)) { subx = 2; suby = 2; }
    else if (avs_is_yv16(vi)) { subx = 2; suby = 1; }
    apply_luma(avs_get_write_ptr_p(frame, AVS_PLANAR_Y), avs_get_pitch_p(frame, AVS_PLANAR_Y),
               vi->width, vi->height, d, factor);
    if (!avs_is_y8(vi)) {
        apply_chroma(avs_get_write_ptr_p(frame, AVS_PLANAR_U), avs_get_pitch_p(frame, AVS_PLANAR_U),
                     avs_get_row_size_p(frame, AVS_PLANAR_U), avs_get_height_p(frame, AVS_PLANAR_U),
                     d, factor, subx, suby, 0);
        apply_chroma(avs_get_write_ptr_p(frame, AVS_PLANAR_V), avs_get_pitch_p(frame, AVS_PLANAR_V),
                     avs_get_row_size_p(frame, AVS_PLANAR_V), avs_get_height_p(frame, AVS_PLANAR_V),
                     d, factor, subx, suby, 1);
    }
    return frame;
}

static void AVSC_CC delogo_free(AVS_FilterInfo *fi) {
    DelogoData *d = (DelogoData *)fi->user_data;
    if (d) {
        free(d->pixels);
        free(d);
        fi->user_data = NULL;
    }
}

static AVS_Value AVSC_CC delogo_create(AVS_ScriptEnvironment *env, AVS_Value args, void *user_data) {
    (void)user_data;
    AVS_Clip *child = avs_take_clip(avs_array_elt(args, 0), env);
    const AVS_VideoInfo *vi = avs_get_video_info(child);
    if (!avs_is_yv12(vi) && !avs_is_yv16(vi) && !avs_is_yv24(vi) && !avs_is_yuy2(vi) && !avs_is_y8(vi)) {
        avs_release_clip(child);
        return avs_new_value_error("DelogoHD: YV12/YV16/YV24/YUY2/Y8 の映像が必要です");
    }
    if (!avs_defined(avs_array_elt(args, 1))) {
        avs_release_clip(child);
        return avs_new_value_error("DelogoHD: logofile を指定してください");
    }
    DelogoData *d = (DelogoData *)calloc(1, sizeof(DelogoData));
    if (!d) { avs_release_clip(child); return avs_new_value_error("DelogoHD: メモリを確保できません"); }
    const char *error = load_logo(avs_as_string(avs_array_elt(args, 1)), d);
    if (error) {
        free(d->pixels); free(d); avs_release_clip(child);
        return avs_new_value_error(error);
    }
    d->start = avs_defined(avs_array_elt(args, 2)) ? avs_as_int(avs_array_elt(args, 2)) : 0;
    d->end = avs_defined(avs_array_elt(args, 3)) ? avs_as_int(avs_array_elt(args, 3)) : vi->num_frames - 1;
    d->fadein = avs_defined(avs_array_elt(args, 4)) ? avs_as_int(avs_array_elt(args, 4)) : 0;
    d->fadeout = avs_defined(avs_array_elt(args, 5)) ? avs_as_int(avs_array_elt(args, 5)) : 0;
    if (d->start < 0) d->start = 0;
    if (d->end >= vi->num_frames) d->end = vi->num_frames - 1;
    AVS_FilterInfo *fi = NULL;
    AVS_Clip *clip = avs_new_c_filter(env, &fi, avs_new_value_clip(child), 1);
    fi->user_data = d;
    fi->get_frame = delogo_get_frame;
    fi->free_filter = delogo_free;
    return avs_new_value_clip(clip);
}

const char *AVSC_CC avisynth_c_plugin_init(AVS_ScriptEnvironment *env) {
    avs_add_function(env, "DelogoHD",
                     "c[logofile]s[start]i[end]i[fadein]i[fadeout]i",
                     delogo_create, NULL);
    return "DelogoHD (TS Encode Flow Linux)";
}
