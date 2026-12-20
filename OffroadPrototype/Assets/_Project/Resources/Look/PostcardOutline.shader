// The postcard look's soft outline: where depth jumps (an object against what's behind it) or the surface turns
// sharply, the picture is darkened a little toward a warm ink colour. It fades out with distance so far hills
// and grass stay soft. Drawn as a multiply over the finished image, before post-processing.
Shader "Hidden/Offroad/PostcardOutline"
{
    HLSLINCLUDE

    #pragma vertex Vert
    #pragma target 4.5
    #pragma only_renderers d3d11 playstation xboxone xboxseries vulkan metal switch switch2

    #include "Packages/com.unity.render-pipelines.high-definition/Runtime/RenderPipeline/RenderPass/CustomPass/CustomPassCommon.hlsl"
    #include "Packages/com.unity.render-pipelines.high-definition/Runtime/Material/NormalBuffer.hlsl"

    float _Strength;     // 0..1: how dark a full edge gets
    float _Near;         // metres: full strength up to here
    float _Far;          // metres: gone by here
    float _DepthEdge;    // relative depth jump that counts as an edge
    float _NormalEdge;   // 1 - dot(n1, n2) that counts as a crease
    float4 _Ink;         // colour the edge leans toward (multiplied in)

    float EyeDepth(int2 p)
    {
        float d = LoadCameraDepth(clamp(p, int2(0, 0), int2(_ScreenSize.xy) - 1));
        return d <= 0.0 ? 1e6 : LinearEyeDepth(d, _ZBufferParams);   // sky: very far
    }

    float3 NormalAt(int2 p)
    {
        NormalData n;
        DecodeFromNormalBuffer(uint2(clamp(p, int2(0, 0), int2(_ScreenSize.xy) - 1)), n);
        return n.normalWS;
    }

    float4 FullScreenPass(Varyings varyings) : SV_Target
    {
        UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(varyings);
        int2 p = int2(varyings.positionCS.xy);
        float d = EyeDepth(p);
        if (d > _Far) return float4(1, 1, 1, 1);

        float3 n = NormalAt(p);
        float depthEdge = 0, normalEdge = 0;
        int2 offs[4] = { int2(1, 0), int2(-1, 0), int2(0, 1), int2(0, -1) };
        [unroll] for (int i = 0; i < 4; i++)
        {
            float dn = EyeDepth(p + offs[i]);
            // Only the near side of a jump gets the line, so a line is one pixel and sits on the object.
            depthEdge = max(depthEdge, saturate(((dn - d) / d - _DepthEdge) / _DepthEdge));
            normalEdge = max(normalEdge, saturate(((1.0 - dot(n, NormalAt(p + offs[i]))) - _NormalEdge) / _NormalEdge));
        }
        float edge = max(depthEdge, normalEdge * 0.6);
        float fade = 1.0 - saturate((d - _Near) / max(_Far - _Near, 1.0));
        float k = edge * fade * _Strength;
        return float4(lerp(float3(1, 1, 1), _Ink.rgb, k), 1);
    }

    ENDHLSL

    SubShader
    {
        Tags{ "RenderPipeline" = "HDRenderPipeline" }
        Pass
        {
            Name "Outline"
            ZWrite Off
            ZTest Always
            Blend DstColor Zero
            Cull Off

            HLSLPROGRAM
                #pragma fragment FullScreenPass
            ENDHLSL
        }
    }
    Fallback Off
}
