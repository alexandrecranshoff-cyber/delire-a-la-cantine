// Rendu BD de la cantine : ombrage en deux tons, ombres portées adoucies, contour à l'encre (coque retournée).
// Sert aux personnages (habits à la couleur de la bande, taches de nourriture, éclair quand ils sont touchés)
// comme au décor (couleur par sommet, texture répétée). Portage de personnage.gdshader et contour.gdshader.
Shader "Cantine/Toon"
{
    Properties
    {
        _BaseMap ("Texture", 2D) = "white" {}
        _BaseColor ("Couleur", Color) = (1,1,1,1)
        [Toggle(_VERTEX_COLOR)] _VertexColor ("Couleur par sommet", Float) = 0
        [Toggle(_CHARACTER)] _Character ("Personnage", Float) = 0
        _ShadeColor ("Ombre", Color) = (0.74, 0.72, 0.86, 1)
        _ShadowStrength ("Force des ombres portées", Range(0,1)) = 0.8
        _Saturation ("Saturation", Range(0,2)) = 1
        _ClothMask ("Masque des habits", 2D) = "black" {}
        _ClothColor ("Couleur de la bande", Color) = (1,1,1,1)
        _ClothAmount ("Habits repeints", Range(0,1)) = 0
        _ClothRef ("Luminosité de l'habit", Float) = 0.4
        _Tint ("Teinte d'état", Color) = (1,1,1,1)
        _TintAmount ("Force de la teinte", Range(0,1)) = 0
        _Flash ("Éclair", Range(0,1)) = 0
        _Dim ("Assombri", Range(0,1)) = 0
        _OutlineWidth ("Contour (m)", Float) = 0.012
        _OutlineColor ("Encre", Color) = (0.11, 0.11, 0.11, 1)
        _Fade ("Transparence (brouillard)", Range(0,1)) = 1
        [Toggle(_WORLD_UV)] _WorldUV ("Texture plaquée dans le monde", Float) = 0
        _WorldScale ("Échelle monde", Vector) = (1,1,1,0)
        _WorldOffset ("Décalage monde", Vector) = (0,0,0,0)
        [Toggle(_UNLIT)] _Unlit ("Sans lumière", Float) = 0
        [Enum(Off,0,Front,1,Back,2)] _Cull ("Faces", Float) = 2
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #define MAX_STAINS 20
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST; half4 _BaseColor; half4 _ShadeColor; half _ShadowStrength; half _Saturation;
            half4 _ClothColor; half _ClothAmount; half _ClothRef; half4 _Tint; half _TintAmount; half _Flash; half _Dim;
            float _OutlineWidth; half4 _OutlineColor; half _Fade; float4 _WorldScale; float4 _WorldOffset; half _Cull;
        CBUFFER_END
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        TEXTURE2D(_ClothMask); SAMPLER(sampler_ClothMask);
        // Taches (repère du modèle au repos) : centre + rayon, couleur + opacité, normale + graine.
        float4 _StainPos[MAX_STAINS]; float4 _StainCol[MAX_STAINS]; float4 _StainNrm[MAX_STAINS];

        float Hash(float3 p) { p = frac(p * 0.3183099 + float3(0.71, 0.113, 0.419)); p *= 17.0; return frac(p.x * p.y * p.z * (p.x + p.y + p.z)); }
        float Noise(float3 x)
        {
            float3 i = floor(x); float3 f = frac(x); f = f * f * (3.0 - 2.0 * f);
            return lerp(lerp(lerp(Hash(i), Hash(i + float3(1,0,0)), f.x), lerp(Hash(i + float3(0,1,0)), Hash(i + float3(1,1,0)), f.x), f.y),
                        lerp(lerp(Hash(i + float3(0,0,1)), Hash(i + float3(1,0,1)), f.x), lerp(Hash(i + float3(0,1,1)), Hash(i + float3(1,1,1)), f.x), f.y), f.z);
        }
        ENDHLSL

        Pass
        {
            Name "ForwardToon"
            Tags { "LightMode" = "UniversalForward" }
            Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ _VERTEX_COLOR
            #pragma multi_compile_local _ _CHARACTER
            #pragma multi_compile_local _ _WORLD_UV
            #pragma multi_compile_local _ _UNLIT
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog

            struct A { float4 pos : POSITION; float3 nrm : NORMAL; float2 uv : TEXCOORD0; float3 rest : TEXCOORD2; float3 restN : TEXCOORD3; half4 col : COLOR; };
            struct V { float4 cs : SV_POSITION; float2 uv : TEXCOORD0; float3 ws : TEXCOORD1; float3 nws : TEXCOORD2; float3 rest : TEXCOORD3; float3 restN : TEXCOORD4; half4 col : COLOR; half fog : TEXCOORD5; };

            V vert(A a)
            {
                V v;
                VertexPositionInputs p = GetVertexPositionInputs(a.pos.xyz);
                v.cs = p.positionCS; v.ws = p.positionWS;
                v.nws = TransformObjectToWorldNormal(a.nrm);
                v.uv = TRANSFORM_TEX(a.uv, _BaseMap);
                v.rest = a.rest; v.restN = a.restN;
                v.col = a.col;
                v.fog = ComputeFogFactor(p.positionCS.z);
                return v;
            }

            half4 frag(V v) : SV_Target
            {
                #if _WORLD_UV
                    // Plaquage sur trois plans (comme uv1_triplanar de Godot) : carrelage et murs sans coutures.
                    float3 wp = v.ws * _WorldScale.xyz + _WorldOffset.xyz;
                    float3 bw = pow(abs(normalize(v.nws)), 4.0); bw /= (bw.x + bw.y + bw.z);
                    half3 col = (SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, wp.zy).rgb * bw.x
                               + SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, wp.xz).rgb * bw.y
                               + SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, float2(wp.x, wp.y)).rgb * bw.z) * _BaseColor.rgb;
                #else
                    half3 col = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, v.uv).rgb * _BaseColor.rgb;
                #endif
                #if _VERTEX_COLOR
                    col *= v.col.rgb;
                #endif
                float wet = 0;
                #if _CHARACTER
                    // Habits : on garde les plis (la luminosité) et on prend la teinte de la bande.
                    half cloth = SAMPLE_TEXTURE2D(_ClothMask, sampler_ClothMask, v.uv).r * _ClothAmount;
                    if (cloth > 0.001)
                    {
                        half lum = dot(col, half3(0.299, 0.587, 0.114));
                        half k = lum / _ClothRef;
                        half3 dyed = _ClothColor.rgb * min(k, 1.0) + (1.0 - _ClothColor.rgb) * saturate(k - 1.0) * 0.55;
                        col = lerp(col, dyed, cloth);
                    }
                    // Taches : contour irrégulier, bord plus foncé, coulure, reflets mouillés.
                    for (int i = 0; i < MAX_STAINS; i++)
                    {
                        float4 sp = _StainPos[i];
                        if (sp.w <= 0.0) continue;
                        float3 rel = v.rest - sp.xyz;
                        rel.y *= rel.y < 0.0 ? 0.62 : 1.0;
                        float d = length(rel) / sp.w;
                        if (d > 1.6) continue;
                        float4 sn = _StainNrm[i];
                        float3 q = v.rest * 34.0 + sn.w * 13.7;
                        float n = Noise(q) * 0.65 + Noise(q * 2.3) * 0.35;
                        float edge = d + (n - 0.5) * 0.7;
                        float facing = smoothstep(-0.15, 0.3, dot(normalize(v.restN), sn.xyz));
                        float cover = (1.0 - smoothstep(0.86, 0.98, edge)) * facing;
                        if (cover <= 0.0) continue;
                        float4 sc = _StainCol[i];
                        float rim = smoothstep(0.62, 0.9, edge);
                        float lumps = Noise(q * 3.1) - 0.5;
                        float3 paint = sc.rgb * (1.0 - 0.38 * rim) * (1.0 + lumps * 0.22);
                        col = lerp(col, paint, cover * sc.a);
                        if (sp.w > 0.05)
                        {
                            float3 g = v.rest - (sp.xyz + float3(0.18, 0.32, 0.0) * sp.w);
                            float dg = length(g * float3(1.0, 1.6, 1.0)) / (0.2 * sp.w);
                            wet = max(wet, cover * sc.a * (1.0 - smoothstep(0.6, 1.0, dg)));
                        }
                    }
                #endif
                #if _UNLIT
                    return half4(MixFog(col, v.fog), 1);
                #endif
                Light l = GetMainLight(TransformWorldToShadowCoord(v.ws));
                half ndl = dot(normalize(v.nws), l.direction);
                half lit = smoothstep(-0.04, 0.06, ndl);
                // Ombre portée en deux tons aussi : on garde un aplat franc.
                half sh = smoothstep(0.35, 0.65, l.shadowAttenuation);
                lit *= lerp(1.0, sh, _ShadowStrength);
                col *= lerp(_ShadeColor.rgb, 1.0, lit);
                col = lerp(col, 1.0, wet * lit * 0.75);
                half grey = dot(col, half3(0.299, 0.587, 0.114));
                col = lerp(grey.xxx, col, _Saturation);
                grey = dot(col, half3(0.299, 0.587, 0.114));
                col = lerp(col, _Tint.rgb * (0.35 + grey * 0.9), _TintAmount);
                col = lerp(col, 1.0, _Flash);
                col = lerp(col, col * 0.62, _Dim);
                col = MixFog(col, v.fog);
                return half4(col, 1);
            }
            ENDHLSL
        }

        Pass
        {
            // Contour à l'encre : la silhouette gonflée le long des normales, dont on ne voit que l'envers.
            Name "Outline"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Front
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            struct A { float4 pos : POSITION; float3 nrm : NORMAL; };
            struct V { float4 cs : SV_POSITION; half fog : TEXCOORD0; };
            V vert(A a)
            {
                V v;
                float3 ws = TransformObjectToWorld(a.pos.xyz);
                float3 n = TransformObjectToWorldNormal(a.nrm);
                // Largeur en mètres, un peu plus fine de près pour ne pas épaissir les visages.
                float dist = length(GetCameraPositionWS() - ws);
                // En vue orthographique la distance ne dit rien : la largeur suit le zoom (réglée par le jeu).
                float w = _OutlineWidth * (unity_OrthoParams.w > 0.5 ? 1.0 : clamp(dist / 12.0, 0.55, 1.6));
                ws += n * w;
                v.cs = TransformWorldToHClip(ws);
                // Sans contour (décor dont l'encre est dans le maillage) : sommet rejeté hors de l'écran.
                if (_OutlineWidth <= 0) v.cs = float4(0, 0, 0, -1);
                v.fog = ComputeFogFactor(v.cs.z);
                return v;
            }
            half4 frag(V v) : SV_Target { return half4(MixFog(_OutlineColor.rgb, v.fog), 1); }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0 Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            float3 _LightDirection; float3 _LightPosition;
            struct A { float4 pos : POSITION; float3 nrm : NORMAL; };
            float4 vert(A a) : SV_POSITION
            {
                float3 ws = TransformObjectToWorld(a.pos.xyz);
                float3 n = TransformObjectToWorldNormal(a.nrm);
                float4 cs = TransformWorldToHClip(ApplyShadowBias(ws, n, _LightDirection));
                #if UNITY_REVERSED_Z
                    cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return cs;
            }
            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            struct A { float4 pos : POSITION; };
            float4 vert(A a) : SV_POSITION { return TransformObjectToHClip(a.pos.xyz); }
            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            struct A { float4 pos : POSITION; float3 nrm : NORMAL; };
            struct V { float4 cs : SV_POSITION; float3 n : TEXCOORD0; };
            V vert(A a) { V v; v.cs = TransformObjectToHClip(a.pos.xyz); v.n = TransformObjectToWorldNormal(a.nrm); return v; }
            half4 frag(V v) : SV_Target { return half4(NormalizeNormalPerPixel(v.n), 0); }
            ENDHLSL
        }
    }
}
