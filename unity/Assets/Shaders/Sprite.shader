// Dessins plats (décor mural, projectiles, éclaboussures, bulles) : texture avec transparence, sans lumière.
Shader "Cantine/Sprite"
{
    Properties
    {
        _BaseMap ("Texture", 2D) = "white" {}
        _BaseColor ("Couleur", Color) = (1,1,1,1)
        [Enum(Off,0,Back,2)] _Cull ("Faces", Float) = 2
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("Profondeur", Float) = 4
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off Cull [_Cull] ZTest [_ZTest]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial) float4 _BaseMap_ST; half4 _BaseColor; half _Cull; half _ZTest; CBUFFER_END
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            struct A { float4 pos : POSITION; float2 uv : TEXCOORD0; half4 col : COLOR; };
            struct V { float4 cs : SV_POSITION; float2 uv : TEXCOORD0; half4 col : COLOR; };
            V vert(A a) { V v; v.cs = TransformObjectToHClip(a.pos.xyz); v.uv = TRANSFORM_TEX(a.uv, _BaseMap); v.col = a.col; return v; }
            half4 frag(V v) : SV_Target { return SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, v.uv) * v.col * _BaseColor; }
            ENDHLSL
        }
    }
}
