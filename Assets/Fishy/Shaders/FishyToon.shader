// Cartoon look for everything in Fishy: flat colour, a hard light/shadow edge,
// a small glossy highlight, a rim of light, and a thick ink outline (inverted hull).
// URP only. If it can't load, Toon.cs falls back to URP/Lit.
Shader "Fishy/Toon"
{
    Properties
    {
        _BaseColor ("Color", Color) = (1, 1, 1, 1)
        _OutlineWidth ("Outline Width", Float) = 0.022
        _OutlineFromCenter ("Outline From Center (cubes)", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            float _OutlineWidth;
            float _OutlineFromCenter;
        CBUFFER_END

        // Set once from code (Look.cs) for the whole game.
        half4 _FishyShadowTint;
        half4 _FishyOutlineColor;
        half4 _FishyRimColor;
        half _FishySoftness;   // 0 = one hard cartoon edge, 1 = soft faceted shading
        half _FishyGloss;      // strength of the glossy blob and rim light
        ENDHLSL

        Pass
        {
            Name "ToonForward"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float fogFactor : TEXCOORD2;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.fogFactor = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normalWS);
                float3 viewDir = normalize(_WorldSpaceCameraPos - i.positionWS);
                Light light = GetMainLight(TransformWorldToShadowCoord(i.positionWS));

                // One hard edge between lit and shadow, cartoon style.
                half ndl = dot(n, light.direction);
                half band = lerp(smoothstep(0.0, 0.05, ndl), saturate(ndl * 0.85 + 0.15), _FishySoftness);
                half shade = smoothstep(0.3, 0.7, light.shadowAttenuation);
                half lit = band * shade;

                half3 baseCol = _BaseColor.rgb;
                half3 lightCol = min(light.color, 1.15);
                half3 col = baseCol * lerp(_FishyShadowTint.rgb, lightCol, lit);

                // Small glossy blob where the sun reflects.
                float3 h = normalize(light.direction + viewDir);
                col += smoothstep(0.972, 0.98, dot(n, h)) * lit * 0.3 * _FishyGloss;

                // Rim of light around the edge.
                half rim = smoothstep(0.66, 0.72, 1.0 - saturate(dot(n, viewDir)));
                col += rim * _FishyRimColor.rgb * _FishyRimColor.a * (0.4 + 0.6 * lit) * _FishyGloss;

                col = MixFog(col, i.fogFactor);
                return half4(col, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            // Draws the back faces pushed outward: shows up as an ink outline.
            Name "Outline"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Front
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float fogFactor : TEXCOORD0;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 positionWS = TransformObjectToWorld(v.positionOS.xyz);

                // Thin parts (pupils, rods) get thinner lines.
                float sx = length(UNITY_MATRIX_M._m00_m10_m20);
                float sy = length(UNITY_MATRIX_M._m01_m11_m21);
                float sz = length(UNITY_MATRIX_M._m02_m12_m22);
                float smallest = min(sx, min(sy, sz));
                float width = min(_OutlineWidth, smallest * 0.12);
                // Keep lines readable at a distance.
                float dist = distance(positionWS, _WorldSpaceCameraPos);
                width *= clamp(dist / 7.0, 0.75, 2.5);

                // Cubes have split normals, so push them out from the centre instead.
                float3 fromNormal = TransformObjectToWorldNormal(v.normalOS);
                float3 fromCenter = TransformObjectToWorldDir(v.positionOS.xyz + float3(0.0001, 0.0001, 0.0001));
                float3 dir = normalize(lerp(fromNormal, fromCenter, _OutlineFromCenter));

                positionWS += dir * width;
                o.positionCS = TransformWorldToHClip(positionWS);
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half3 col = lerp(_FishyOutlineColor.rgb, _BaseColor.rgb * 0.3, 0.2);
                col = MixFog(col, i.fogFactor);
                return half4(col, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 positionWS = TransformObjectToWorld(v.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(v.normalOS);
                #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                    float3 lightDir = normalize(_LightPosition - positionWS);
                #else
                    float3 lightDir = _LightDirection;
                #endif
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDir));
                #if UNITY_REVERSED_Z
                    positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                o.positionCS = positionCS;
                return o;
            }

            half4 frag(Varyings i) : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                return o;
            }

            half4 frag(Varyings i) : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                return o;
            }

            half4 frag(Varyings i) : SV_Target { return half4(normalize(i.normalWS), 0.0); }
            ENDHLSL
        }
    }

    FallBack Off
}
