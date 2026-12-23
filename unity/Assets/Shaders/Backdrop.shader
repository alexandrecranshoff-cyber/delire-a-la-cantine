// Fond autour du plateau : violet de nuit qui s'assombrit loin de la salle, avec une trame de points
// façon impression BD (portage de fond.gdshader).
Shader "Cantine/Backdrop"
{
    Properties
    {
        _Center ("Centre", Vector) = (0,0,0,0)
        _HalfSize ("Demi-taille", Vector) = (20,14,0,0)
        _NearColor ("Près", Color) = (0.33, 0.26, 0.42, 1)
        _FarColor ("Loin", Color) = (0.13, 0.1, 0.18, 1)
        _DotColor ("Points", Color) = (0.45, 0.36, 0.55, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial) float4 _Center; float4 _HalfSize; half4 _NearColor; half4 _FarColor; half4 _DotColor; CBUFFER_END
            struct A { float4 pos : POSITION; };
            struct V { float4 cs : SV_POSITION; float3 ws : TEXCOORD0; };
            V vert(A a) { V v; v.ws = TransformObjectToWorld(a.pos.xyz); v.cs = TransformWorldToHClip(v.ws); return v; }
            half4 frag(V v) : SV_Target
            {
                float2 d = abs(v.ws.xz - _Center.xz) - _HalfSize.xy;
                float dist = length(max(d, 0.0));
                float t = smoothstep(0.0, 22.0, dist);
                half3 col = lerp(_NearColor.rgb, _FarColor.rgb, t);
                float2 g = v.ws.xz / 0.6;
                g.x += 0.5 * fmod(floor(abs(g.y)), 2.0);
                float r = length(frac(g) - 0.5);
                float k = 0.17 * (1.0 - t);
                float dots = 1.0 - smoothstep(k, k + 0.05, r);
                col = lerp(col, _DotColor.rgb, dots * 0.35 * (1.0 - t));
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
}
