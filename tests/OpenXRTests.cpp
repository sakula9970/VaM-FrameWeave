// SPDX-License-Identifier: GPL-3.0-only
#include "../openxr/FrameWeaveXR.cpp"
#include <cstdio>
#include <cstdlib>
#include <climits>
#define CHECK(expr) do { if (!(expr)) { std::fprintf(stderr, "OpenXR check failed at %d: %s\n",__LINE__,#expr); std::exit(1); } } while (0)

static unsigned expectedCount = 2;
static XrResult response = XR_SUCCESS;
static XrCompositionLayerBaseHeader overlay{XR_TYPE_COMPOSITION_LAYER_QUAD};
static XrResult XRAPI_CALL inspect(XrSession, const XrFrameEndInfo* frame) {
    CHECK(frame->layerCount == expectedCount);
    CHECK(frame->layers[0] == &overlay);
    if (expectedCount == 2) {
        auto& p = *reinterpret_cast<const XrCompositionLayerProjection*>(frame->layers[1]);
        for (int i = 0; i < 2; ++i) {
            const auto& v = p.views[i];
            CHECK(v.subImage.imageRect.offset.x == i * 960);
            CHECK(v.subImage.imageRect.offset.y == 0);
            CHECK(v.subImage.imageRect.extent.height == 960);
            CHECK(v.fov.angleUp == -0.7f && v.fov.angleDown == 0.9f);
        }
    }
    return response;
}
int main() {
    XrSession session = reinterpret_cast<XrSession>(1);
    XrSwapchain chain = reinterpret_cast<XrSwapchain>(2);
    surfaces[0] = {chain,session,1920,960};
    XrCompositionLayerProjectionView views[2]{};
    for (int i = 0; i < 2; ++i) {
        views[i].subImage = {chain, {{960*i,960},{960,-960}}, 0};
        views[i].fov = {-1,1,0.9f,-0.7f};
    }
    XrCompositionLayerProjection projection{XR_TYPE_COMPOSITION_LAYER_PROJECTION};
    projection.viewCount = 2;
    projection.views = views;
    const XrCompositionLayerBaseHeader* layers[] = {&overlay,reinterpret_cast<const XrCompositionLayerBaseHeader*>(&projection)};
    XrFrameEndInfo frame{XR_TYPE_FRAME_END_INFO};
    frame.layerCount = 2;
    frame.layers = layers;
    finish = inspect;
    CHECK(endFrame(session,&frame) == XR_SUCCESS && FrameWeaveXRStatus() == 1);
    CHECK(views[0].subImage.imageRect.extent.height == -960 && views[1].fov.angleDown == -0.7f);
    auto positive = views[0];
    positive.subImage.imageRect = {{0,0},{960,960}};
    CHECK(rectify(positive,session) && positive.fov.angleUp == 0.9f);
    response = XR_ERROR_RUNTIME_FAILURE;
    CHECK(endFrame(session,&frame) == response && FrameWeaveXRStatus() == -1);
    expectedCount = 1;
    response = XR_SUCCESS;
    for (int bad : {INT_MIN, -961, 0, INT_MAX}) {
        views[1].subImage.imageRect.extent.height = bad;
        CHECK(endFrame(session,&frame) == XR_SUCCESS && FrameWeaveXRStatus() == 0);
        CHECK(frame.layerCount == 2 && frame.layers == layers);
    }
    views[1].subImage.imageRect = {{961,0},{960,960}};
    CHECK(endFrame(session,&frame) == XR_SUCCESS && FrameWeaveXRStatus() == 0);
    CHECK(!rectify(positive,reinterpret_cast<XrSession>(3)));
    std::puts("OpenXR stereo, invalid rectangles, overlays, failure and input immutability passed");
}
