// Cartoon sea: rolling waves moved in the vertex shader, shallow-to-deep colour,
// light stripes on the wave crests, sparkles, and animated foam at the shore.
// The waves are only visual; gameplay uses a flat water level.
Shader "Fishy/ToonWater"
{
    Properties
    {
        _ShallowColor ("Shallow", Color) = (0.35, 0.85, 0.9, 1)
        _DeepColor ("Deep", Color) = (0.1, 0.45, 0.75, 1)
        _CrestColor ("Crest", Color) = (0.6, 0.95, 1, 1)
        _FoamColor ("Foam", Color) = (1, 1, 1, 1)
        _ShoreZ ("Shore Z", Float) = 0.6
        _WaveHeight ("Wave Height", Float) = 0.07
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _ShallowColor;
            half4 _DeepColor;
            half4 _CrestColor;
            half4 _FoamColor;
            float _ShoreZ;
            float _WaveHeight;
        CBUFFER_END

        // Wave height (-1..1 roughly) and its slope in x and z.
        float3 Waves(float2 p, float t)
        {
            float a1 = p.x * 0.35 + t * 1.3;
            float a2 = p.y * 0.5 - t * 1.1 + p.x * 0.2;
            float a3 = (p.x + p.y) * 0.9 + t * 2.1;
            float h = sin(a1) * 0.5 + sin(a2) * 0.35 + sin(a3) * 0.15;
            float dx = cos(a1) * 0.5 * 0.35 + cos(a2) * 0.35 * 0.2 + cos(a3) * 0.15 * 0.9;
            float dz = cos(a2) * 0.35 * 0.5 + cos(a3) * 0.15 * 0.9;
            return float3(h, dx, dz);
        }

        // Calm right at the shore so the foam line sits still.
        float Calm(float z) { return saturate((z - _ShoreZ) / 3.0); }

        float3 Displace(float3 positionWS, out float3 normalWS, out float height)
        {
            float3 w = Waves(positionWS.xz, _Time.y);
            float amp = _WaveHeight * Calm(positionWS.z);
            positionWS.y += w.x * amp;
            normalWS = normalize(float3(-w.y * amp, 1.0, -w.z * amp));
            height = w.x;
            return positionWS;
        }
        ENDHLSL

        Pass
        {
            Name "WaterForward"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes { float4 positionOS : POSITION; };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float height : TEXCOORD2;
                float fogFactor : TEXCOORD3;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 n;
                float h;
                float3 positionWS = Displace(TransformObjectToWorld(v.positionOS.xyz), n, h);
                o.positionWS = positionWS;
                o.normalWS = n;
                o.height = h;
                o.positionCS = TransformWorldToHClip(positionWS);
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float t = _Time.y;
                float z = i.positionWS.z;
                float x = i.positionWS.x;

                half depth = saturate((z - _ShoreZ) / 14.0);
                half3 col = lerp(_ShallowColor.rgb, _DeepColor.rgb, depth);

                // Lighter stripes on the crests.
                half crest = step(0.55, i.height + sin(x * 2.1 + z * 1.3) * 0.08);
                col = lerp(col, _CrestColor.rgb, crest * 0.45);

                // Cartoon sparkles where the sun hits.
                Light light = GetMainLight();
                float3 viewDir = normalize(_WorldSpaceCameraPos - i.positionWS);
                float3 h = normalize(light.direction + viewDir);
                float wobble = sin(x * 3.7 + t * 2.0) * sin(z * 4.3 - t * 1.7);
                half sparkle = step(0.985, dot(normalize(i.normalWS + float3(wobble * 0.08, 0, wobble * 0.08)), h));
                col = lerp(col, _FoamColor.rgb, sparkle * 0.9);

                // Foam: a wobbly band at the shore, plus a second line that comes and goes.
                float edge = _ShoreZ + 0.55 + sin(x * 0.8 + t * 1.5) * 0.22 + sin(x * 2.3 - t * 2.0) * 0.08;
                half foam = step(z, edge);
                float wave2 = _ShoreZ + 1.4 + sin(t * 0.9) * 0.6 + sin(x * 1.1 + t) * 0.15;
                foam = max(foam, step(abs(z - wave2), 0.09) * step(0.0, sin(x * 1.7 + t * 0.6) + 0.3));
                col = lerp(col, _FoamColor.rgb, foam);

                col = MixFog(col, i.fogFactor);
                return half4(col, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 n;
                float h;
                o.positionCS = TransformWorldToHClip(Displace(TransformObjectToWorld(v.positionOS.xyz), n, h));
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

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 n;
                float h;
                o.positionCS = TransformWorldToHClip(Displace(TransformObjectToWorld(v.positionOS.xyz), n, h));
                o.normalWS = n;
                return o;
            }

            half4 frag(Varyings i) : SV_Target { return half4(normalize(i.normalWS), 0.0); }
            ENDHLSL
        }
    }

    FallBack Off
}
