static bool sharpOk(HRESULT hr){
    if(SUCCEEDED(hr))return true;
    sharpError=hr;return false;
}
static bool prepareSharp12(Batch12& b){
    if(!root12){
        auto lib=GetModuleHandleW(L"d3d12.dll");
        auto serialize=lib?(decltype(&D3D12SerializeRootSignature))GetProcAddress(lib,"D3D12SerializeRootSignature"):nullptr;
        if(!serialize){sharpError=E_NOINTERFACE;return false;}
        D3D12_DESCRIPTOR_RANGE ranges[]={{D3D12_DESCRIPTOR_RANGE_TYPE_SRV,1,0,0,0},
                                        {D3D12_DESCRIPTOR_RANGE_TYPE_UAV,1,0,0,1}};
        D3D12_ROOT_PARAMETER p[2]={};
        p[0].ParameterType=D3D12_ROOT_PARAMETER_TYPE_DESCRIPTOR_TABLE;
        p[0].DescriptorTable={2,ranges};
        p[1].ParameterType=D3D12_ROOT_PARAMETER_TYPE_32BIT_CONSTANTS;
        p[1].Constants={0,0,4};
        D3D12_ROOT_SIGNATURE_DESC desc={2,p};
        ID3DBlob* blob=nullptr;
        if(!sharpOk(serialize(&desc,D3D_ROOT_SIGNATURE_VERSION_1,&blob,nullptr)))return false;
        HRESULT hr=dev12->CreateRootSignature(0,blob->GetBufferPointer(),blob->GetBufferSize(),IID_PPV_ARGS(&root12));
        drop(blob);
        if(!sharpOk(hr))return false;
    }
    if(!pipeline12){
        ID3DBlob* code=nullptr;
        if(!shaderCode(code))return false;
        D3D12_COMPUTE_PIPELINE_STATE_DESC desc={};
        desc.pRootSignature=root12;
        desc.CS={code->GetBufferPointer(),code->GetBufferSize()};
        HRESULT hr=dev12->CreateComputePipelineState(&desc,IID_PPV_ARGS(&pipeline12));
        drop(code);
        if(!sharpOk(hr))return false;
    }
    D3D12_DESCRIPTOR_HEAP_DESC desc={D3D12_DESCRIPTOR_HEAP_TYPE_CBV_SRV_UAV,2,D3D12_DESCRIPTOR_HEAP_FLAG_SHADER_VISIBLE};
    return b.heap||sharpOk(dev12->CreateDescriptorHeap(&desc,IID_PPV_ARGS(&b.heap)));
}
static void sharpen12(Batch12& b,const Frame& f,Resource12* src,Resource12* dst){
    auto cpu=b.heap->GetCPUDescriptorHandleForHeapStart();
    D3D12_SHADER_RESOURCE_VIEW_DESC srv={};
    srv.Format=DXGI_FORMAT_R16G16B16A16_FLOAT;
    srv.ViewDimension=D3D12_SRV_DIMENSION_TEXTURE2D;
    srv.Shader4ComponentMapping=D3D12_DEFAULT_SHADER_4_COMPONENT_MAPPING;
    srv.Texture2D.MipLevels=1;
    dev12->CreateShaderResourceView(src,&srv,cpu);
    cpu.ptr+=dev12->GetDescriptorHandleIncrementSize(D3D12_DESCRIPTOR_HEAP_TYPE_CBV_SRV_UAV);
    D3D12_UNORDERED_ACCESS_VIEW_DESC uav={};
    uav.Format=srv.Format;uav.ViewDimension=D3D12_UAV_DIMENSION_TEXTURE2D;
    dev12->CreateUnorderedAccessView(dst,nullptr,&uav,cpu);
    auto list=b.list;
    list->SetPipelineState(pipeline12);
    list->SetComputeRootSignature(root12);
    list->SetDescriptorHeaps(1,&b.heap);
    list->SetComputeRootDescriptorTable(0,b.heap->GetGPUDescriptorHandleForHeapStart());
    struct {float gain;int w,h,pad;} data={f.amount,f.ow,f.oh,0};
    list->SetComputeRoot32BitConstants(1,4,&data,0);
    list->Dispatch((f.ow+7)/8,(f.oh+7)/8,1);
}
