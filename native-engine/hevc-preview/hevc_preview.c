#include <stdint.h>
#include <stdlib.h>
#include <string.h>

#include <libavcodec/avcodec.h>
#include <libavutil/avutil.h>
#include <libavutil/frame.h>
#include <libavutil/imgutils.h>
#include <libavutil/log.h>
#include <libswscale/swscale.h>

#ifdef _WIN32
#define EXPORT __declspec(dllexport)
#else
#define EXPORT __attribute__((visibility("default")))
#endif

typedef struct HevcPreviewCtx {
    AVCodecContext *codec_ctx;
    AVFrame *frame;
    AVFrame *tmp_frame;
    AVPacket *pkt;
    struct SwsContext *sws;
    int last_src_w, last_src_h, last_src_fmt;
    int last_dst_w, last_dst_h;
    int last_colorspace, last_range;
} HevcPreviewCtx;

EXPORT uint32_t hevc_preview_abi_version(void) {
    return 1u;
}

EXPORT void *hevc_preview_create(int threads) {
    av_log_set_level(AV_LOG_QUIET);

    const AVCodec *codec = avcodec_find_decoder(AV_CODEC_ID_HEVC);
    if (!codec) return NULL;

    HevcPreviewCtx *ctx = (HevcPreviewCtx *)calloc(1, sizeof(HevcPreviewCtx));
    if (!ctx) return NULL;

    ctx->codec_ctx = avcodec_alloc_context3(codec);
    ctx->frame = av_frame_alloc();
    ctx->tmp_frame = av_frame_alloc();
    ctx->pkt = av_packet_alloc();
    if (!ctx->codec_ctx || !ctx->frame || !ctx->tmp_frame || !ctx->pkt) {
        if (ctx->pkt) av_packet_free(&ctx->pkt);
        if (ctx->tmp_frame) av_frame_free(&ctx->tmp_frame);
        if (ctx->frame) av_frame_free(&ctx->frame);
        if (ctx->codec_ctx) avcodec_free_context(&ctx->codec_ctx);
        free(ctx);
        return NULL;
    }

    ctx->codec_ctx->flags |= AV_CODEC_FLAG_LOW_DELAY;
    ctx->codec_ctx->thread_type = FF_THREAD_SLICE;
    ctx->codec_ctx->thread_count = (threads > 0 && threads <= 16) ? threads : 2;
    ctx->codec_ctx->err_recognition = 0;

    if (avcodec_open2(ctx->codec_ctx, codec, NULL) < 0) {
        av_packet_free(&ctx->pkt);
        av_frame_free(&ctx->tmp_frame);
        av_frame_free(&ctx->frame);
        avcodec_free_context(&ctx->codec_ctx);
        free(ctx);
        return NULL;
    }

    ctx->last_src_fmt = AV_PIX_FMT_NONE;
    ctx->last_colorspace = -1;
    ctx->last_range = -1;
    return ctx;
}

EXPORT void hevc_preview_reset(void *handle) {
    HevcPreviewCtx *ctx = (HevcPreviewCtx *)handle;
    if (!ctx || !ctx->codec_ctx) return;
    avcodec_flush_buffers(ctx->codec_ctx);
}

EXPORT void hevc_preview_destroy(void *handle) {
    HevcPreviewCtx *ctx = (HevcPreviewCtx *)handle;
    if (!ctx) return;
    if (ctx->sws) sws_freeContext(ctx->sws);
    if (ctx->pkt) av_packet_free(&ctx->pkt);
    if (ctx->tmp_frame) av_frame_free(&ctx->tmp_frame);
    if (ctx->frame) av_frame_free(&ctx->frame);
    if (ctx->codec_ctx) avcodec_free_context(&ctx->codec_ctx);
    free(ctx);
}

static int map_sws_cs(enum AVColorSpace cs, int h) {
    switch (cs) {
        case AVCOL_SPC_BT709: return SWS_CS_ITU709;
        case AVCOL_SPC_BT470BG:
        case AVCOL_SPC_SMPTE170M: return SWS_CS_ITU601;
        case AVCOL_SPC_SMPTE240M: return SWS_CS_SMPTE240M;
        case AVCOL_SPC_BT2020_NCL:
        case AVCOL_SPC_BT2020_CL: return SWS_CS_BT2020;
        default: return (h >= 720) ? SWS_CS_ITU709 : SWS_CS_ITU601;
    }
}

/*
 * Decodes one Annex-B HEVC access unit and converts to BGRA32.
 * Returns:
 *   1  = frame decoded and written to out_bgra
 *   0  = no frame output yet (need more data / non-output NAL)
 *  -1  = invalid args or decode error
 *  -2  = out_cap too small (out_w, out_h, out_stride populated with required size)
 */
EXPORT int hevc_preview_decode(
    void *handle,
    const uint8_t *data,
    int len,
    int max_dim,
    uint8_t *out_bgra,
    int out_cap,
    int *out_w,
    int *out_h,
    int *out_stride
) {
    HevcPreviewCtx *ctx = (HevcPreviewCtx *)handle;
    if (!ctx || !ctx->codec_ctx || !data || len <= 0 || !out_w || !out_h || !out_stride)
        return -10;

    av_packet_unref(ctx->pkt);
    if (av_new_packet(ctx->pkt, len) < 0)
        return -11;
    memcpy(ctx->pkt->data, data, (size_t)len);

    int ret = avcodec_send_packet(ctx->codec_ctx, ctx->pkt);
    av_packet_unref(ctx->pkt);
    if (ret < 0 && ret != AVERROR(EAGAIN)) {
        return -12;
    }

    int got = 0;
    for (;;) {
        int r = avcodec_receive_frame(ctx->codec_ctx, ctx->tmp_frame);
        if (r == 0) {
            AVFrame *swap = ctx->frame;
            ctx->frame = ctx->tmp_frame;
            ctx->tmp_frame = swap;
            got = 1;
            continue;
        }
        if (r == AVERROR(EAGAIN) || r == AVERROR_EOF) break;
        return -13;
    }

    if (!got) return 0;

    int src_w = ctx->frame->width;
    int src_h = ctx->frame->height;
    int src_fmt = ctx->frame->format;
    if (src_w <= 0 || src_h <= 0 || src_fmt == AV_PIX_FMT_NONE) return -14;

    int dst_w = src_w;
    int dst_h = src_h;
    if (max_dim > 0) {
        int longest = (src_w > src_h) ? src_w : src_h;
        if (longest > max_dim) {
            dst_w = (int)(((int64_t)src_w * max_dim + longest / 2) / longest);
            dst_h = (int)(((int64_t)src_h * max_dim + longest / 2) / longest);
            if (dst_w < 2) dst_w = 2;
            if (dst_h < 2) dst_h = 2;
            dst_w &= ~1;
            dst_h &= ~1;
        }
    }

    int stride = dst_w * 4;
    int64_t needed = (int64_t)stride * dst_h;
    *out_w = dst_w;
    *out_h = dst_h;
    *out_stride = stride;

    if (!out_bgra || out_cap < needed) {
        return -2;
    }

    int cs = map_sws_cs(ctx->frame->colorspace, src_h);
    int full_range = (ctx->frame->color_range == AVCOL_RANGE_JPEG) ? 1 : 0;

    if (!ctx->sws ||
        ctx->last_src_w != src_w || ctx->last_src_h != src_h || ctx->last_src_fmt != src_fmt ||
        ctx->last_dst_w != dst_w || ctx->last_dst_h != dst_h ||
        ctx->last_colorspace != cs || ctx->last_range != full_range)
    {
        ctx->sws = sws_getCachedContext(
            ctx->sws,
            src_w, src_h, (enum AVPixelFormat)src_fmt,
            dst_w, dst_h, AV_PIX_FMT_BGRA,
            SWS_BILINEAR, NULL, NULL, NULL
        );
        if (!ctx->sws) return -15;

        const int *inv_table = sws_getCoefficients(cs);
        const int *table = sws_getCoefficients(SWS_CS_DEFAULT);
        sws_setColorspaceDetails(ctx->sws, inv_table, full_range, table, 1, 0, 1 << 16, 1 << 16);

        ctx->last_src_w = src_w;
        ctx->last_src_h = src_h;
        ctx->last_src_fmt = src_fmt;
        ctx->last_dst_w = dst_w;
        ctx->last_dst_h = dst_h;
        ctx->last_colorspace = cs;
        ctx->last_range = full_range;
    }

    uint8_t *dst_planes[4] = { out_bgra, NULL, NULL, NULL };
    int dst_linesizes[4] = { stride, 0, 0, 0 };
    sws_scale(
        ctx->sws,
        (const uint8_t *const *)ctx->frame->data,
        ctx->frame->linesize,
        0,
        src_h,
        dst_planes,
        dst_linesizes
    );

    return 1;
}
