// Explicit OpenXR layer for the VaM OpenComposite process, D3D11 double-wide only.
// The pinned OpenComposite creates one instance at a time (including its startup probe).
#define XR_NO_PROTOTYPES
#include "openxr_loader_negotiation.h"
#include <atomic>
#include <cstring>
#include <mutex>
#include <utility>

namespace {
constexpr char name[] = "XR_APILAYER_FRAMEWEAVE_vam";
PFN_xrGetInstanceProcAddr downstream;
PFN_xrEndFrame finish;
PFN_xrDestroyInstance destroy;
PFN_xrCreateSwapchain makeChain;
PFN_xrDestroySwapchain dropChain;
PFN_xrDestroySession dropSession;
std::atomic<int> state{0}; // 0 waiting, 1 stereo accepted, -1 failed
bool vam;

// Two eye chains and optional OpenComposite overlays. No allocations, readback
// or GPU synchronization in xrEndFrame. Untracked projections are skipped.
struct Surface { XrSwapchain chain; XrSession session; uint32_t width, height; };
Surface surfaces[64]{};
std::mutex surfaceLock;

XrResult XRAPI_CALL createChain(XrSession session, const XrSwapchainCreateInfo* info, XrSwapchain* out) {
    auto result = makeChain(session, info, out);
    if (XR_SUCCEEDED(result)) {
        std::lock_guard<std::mutex> guard(surfaceLock);
        for (auto& item : surfaces) if (!item.chain) {
            item = {*out, session, info->width, info->height};
            break;
        }
    }
    return result;
}

XrResult XRAPI_CALL destroyChain(XrSwapchain chain) {
    auto result = dropChain(chain);
    if (XR_SUCCEEDED(result)) {
        std::lock_guard<std::mutex> guard(surfaceLock);
        for (auto& item : surfaces) if (item.chain == chain) item = {};
    }
    return result;
}

XrResult XRAPI_CALL destroySession(XrSession session) {
    auto result = dropSession(session);
    if (XR_SUCCEEDED(result)) {
        std::lock_guard<std::mutex> guard(surfaceLock);
        for (auto& item : surfaces) if (item.session == session) item = {};
        state = 0;
    }
    return result;
}

// Unity 2018 sometimes supplies uninitialised bounds until the first scene.
// Never negate INT_MIN or send an invalid rectangle. For a reversed V range
// OpenXR expresses the flip via the FOV, keeping the pixel extent positive.
bool rectify(XrCompositionLayerProjectionView& view, XrSession session) {
    const Surface* surface = nullptr;
    for (auto& item : surfaces)
        if (item.chain == view.subImage.swapchain && item.session == session) { surface = &item; break; }
    auto& rect = view.subImage.imageRect;
    auto& pos = rect.offset;
    auto& size = rect.extent;
    if (!surface || pos.x < 0 || pos.y < 0 || size.width <= 0 || !size.height ||
        int64_t(pos.x) + size.width > surface->width || uint32_t(pos.y) > surface->height ||
        int64_t(pos.y) + size.height < 0 || int64_t(pos.y) + size.height > surface->height)
        return false;
    if (size.height < 0) {
        pos.y += size.height;
        size.height = -size.height;
        std::swap(view.fov.angleUp, view.fov.angleDown);
    }
    return true;
}

XrResult XRAPI_CALL endFrame(XrSession session, const XrFrameEndInfo* info) {
    if (!info || !info->layers || !info->layerCount || info->layerCount > 64)
        return finish(session, info);
    uint32_t index = 0;
    while (index < info->layerCount && (!info->layers[index] ||
           info->layers[index]->type != XR_TYPE_COMPOSITION_LAYER_PROJECTION)) ++index;
    if (index == info->layerCount) return finish(session, info);
    auto projection = *reinterpret_cast<const XrCompositionLayerProjection*>(info->layers[index]);
    if (projection.viewCount != 2 || !projection.views) return finish(session, info);
    XrCompositionLayerProjectionView eyes[2] = {projection.views[0], projection.views[1]};
    auto frame = *info;
    const XrCompositionLayerBaseHeader* layers[64];
    bool valid;
    {
        std::lock_guard<std::mutex> guard(surfaceLock);
        valid = rectify(eyes[0], session) && rectify(eyes[1], session);
    }
    projection.views = eyes;
    frame.layerCount = 0;
    for (uint32_t i = 0; i < info->layerCount; ++i) {
        if (i != index) layers[frame.layerCount++] = info->layers[i];
        else if (valid) layers[frame.layerCount++] = reinterpret_cast<const XrCompositionLayerBaseHeader*>(&projection);
    }
    frame.layers = frame.layerCount ? layers : nullptr;
    const auto result = finish(session, &frame);
    state = XR_FAILED(result) ? -1 : valid ? 1 : 0;
    return result;
}

XrResult XRAPI_CALL destroyInstance(XrInstance instance) {
    state = 0;
    for (auto& item : surfaces) item = {};
    return destroy(instance);
}

XrResult XRAPI_CALL lookup(XrInstance instance, const char* fn, PFN_xrVoidFunction* out) {
    if (!downstream) return XR_ERROR_FUNCTION_UNSUPPORTED;
    auto result = downstream(instance, fn, out);
    if (XR_SUCCEEDED(result) && vam && out && *out) {
        if (!strcmp(fn, "xrEndFrame")) *out = reinterpret_cast<PFN_xrVoidFunction>(endFrame);
        if (!strcmp(fn, "xrDestroyInstance")) *out = reinterpret_cast<PFN_xrVoidFunction>(destroyInstance);
        if (!strcmp(fn, "xrCreateSwapchain")) *out = reinterpret_cast<PFN_xrVoidFunction>(createChain);
        if (!strcmp(fn, "xrDestroySwapchain")) *out = reinterpret_cast<PFN_xrVoidFunction>(destroyChain);
        if (!strcmp(fn, "xrDestroySession")) *out = reinterpret_cast<PFN_xrVoidFunction>(destroySession);
    }
    return result;
}

XrResult XRAPI_CALL create(const XrInstanceCreateInfo* info, const XrApiLayerCreateInfo* chain, XrInstance* instance) {
    if (!info || !chain || !chain->nextInfo || !instance) return XR_ERROR_INITIALIZATION_FAILED;
    auto next = chain->nextInfo;
    auto copy = *chain;
    copy.nextInfo = next->next;
    auto result = next->nextCreateApiLayerInstance(info, &copy, instance);
    if (XR_FAILED(result)) return result;
    state = 0;
    downstream = next->nextGetInstanceProcAddr;
    vam = !strcmp(info->applicationInfo.applicationName, "OpenComposite_VaM");
    if (vam) {
        auto resolve = [&](const char* fn) {
            PFN_xrVoidFunction func = nullptr;
            return XR_SUCCEEDED(downstream(*instance, fn, &func)) ? func : nullptr;
        };
        destroy = reinterpret_cast<PFN_xrDestroyInstance>(resolve("xrDestroyInstance"));
        finish = reinterpret_cast<PFN_xrEndFrame>(resolve("xrEndFrame"));
        makeChain = reinterpret_cast<PFN_xrCreateSwapchain>(resolve("xrCreateSwapchain"));
        dropChain = reinterpret_cast<PFN_xrDestroySwapchain>(resolve("xrDestroySwapchain"));
        dropSession = reinterpret_cast<PFN_xrDestroySession>(resolve("xrDestroySession"));
        if (!finish || !destroy || !makeChain || !dropChain || !dropSession) {
            if (destroy) destroy(*instance);
            return XR_ERROR_INITIALIZATION_FAILED;
        }
    }
    return result;
}
}

extern "C" __declspec(dllexport) int FrameWeaveXRStatus() { return state.load(); }

extern "C" __declspec(dllexport) XrResult XRAPI_CALL xrNegotiateLoaderApiLayerInterface(
    const XrNegotiateLoaderInfo* loader, const char* layer, XrNegotiateApiLayerRequest* request) {
    if (!loader || !request || !layer || strcmp(layer, name) ||
        loader->minInterfaceVersion > 1 || loader->maxInterfaceVersion < 1 ||
        loader->maxApiVersion < XR_MAKE_VERSION(1,0,0)) return XR_ERROR_INITIALIZATION_FAILED;
    request->layerInterfaceVersion = 1;
    request->layerApiVersion = XR_MAKE_VERSION(1,0,0);
    request->getInstanceProcAddr = lookup;
    request->createApiLayerInstance = create;
    return XR_SUCCESS;
}
