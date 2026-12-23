// Brouillard de guerre façon BD : un voile violet tramé de points, à bords adoucis (portage de brouillard.gdshader).
// La carte de visibilité a un texel par case : rouge = case cachée au sol, vert = table cachée.
Shader "Cantine/Fog"
{
    Properties
    {
        _HiddenMap ("Carte", 2D) = "black" {}
        _Channel ("Canal (0 sol, 1 tables)", Float) = 0
        _FogColor ("Voile", Color) = (0.09, 0.06, 0.16, 1)
        _Opacity ("Opacité", Float) = 0.62
        _DotScale ("Points par mètre", Float) = 3
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-50" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial) float4 _HiddenMap_ST; half _Channel; half4 _FogColor; half _Opacity; half _DotScale; CBUFFER_END
            TEXTURE2D(_HiddenMap); SAMPLER(sampler_HiddenMap);
            struct A { float4 pos : POSITION; float2 uv : TEXCOORD0; };
            struct V { float4 cs : SV_POSITION; float2 uv : TEXCOORD0; float3 ws : TEXCOORD1; };
            V vert(A a) { V v; v.ws = TransformObjectToWorld(a.pos.xyz); v.cs = TransformWorldToHClip(v.ws); v.uv = a.uv; return v; }
            half4 frag(V v) : SV_Target
            {
                half4 m = SAMPLE_TEXTURE2D(_HiddenMap, sampler_HiddenMap, v.uv);
                float raw = _Channel < 0.5 ? m.r : m.g;
                float hidden = smoothstep(0.42, 0.72, raw);
                clip(hidden - 0.01);
                // Trame de points en quinconce, fixée au sol pour ne pas « nager » quand la caméra bouge.
                float2 p = v.ws.xz * _DotScale;
                p.x += step(1.0, fmod(floor(abs(p.y)), 2.0)) * 0.5;
                float d = length(frac(p) - 0.5);
                float dots = 1.0 - smoothstep(0.26, 0.32, d);
                return half4(_FogColor.rgb * (1.0 - dots * 0.45), hidden * (_Opacity + dots * 0.18));
            }
            ENDHLSL
        }
    }
}
