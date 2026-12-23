// Textes posés dans la scène (numéros de porte, noms, onomatopées) : lettres de la police, toujours devant.
Shader "Cantine/Text"
{
    Properties
    {
        _MainTex ("Police", 2D) = "white" {}
        _Color ("Couleur", Color) = (1,1,1,1)
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("Profondeur", Float) = 8
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Overlay" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off Cull Off ZTest [_ZTest]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial) float4 _MainTex_ST; half4 _Color; half _ZTest; CBUFFER_END
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            struct A { float4 pos : POSITION; float2 uv : TEXCOORD0; half4 col : COLOR; };
            struct V { float4 cs : SV_POSITION; float2 uv : TEXCOORD0; half4 col : COLOR; };
            V vert(A a) { V v; v.cs = TransformObjectToHClip(a.pos.xyz); v.uv = a.uv; v.col = a.col; return v; }
            half4 frag(V v) : SV_Target { half a = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, v.uv).a; return half4(v.col.rgb * _Color.rgb, a * v.col.a * _Color.a); }
            ENDHLSL
        }
    }
}
