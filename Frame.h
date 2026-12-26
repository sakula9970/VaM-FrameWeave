#pragma once
struct Frame{
    ID3D11Texture2D *color,*motion,*depth,*result,*finalTex;
    int w,h,ow,oh,q,model,reset,autoExp;
    float jx,jy,amount,dt; int dlssg,nr;
};
static_assert(sizeof(Frame)==96,"FrameWeave x64 submission ABI");
