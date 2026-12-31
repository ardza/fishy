// Cartoon sky: a soft gradient from the horizon up, with a big round sun.
Shader "Fishy/Sky"
{
    Properties
    {
        _TopColor ("Top", Color) = (0.36, 0.67, 1, 1)
        _HorizonColor ("Horizon", Color) = (0.75, 0.92, 1, 1)
        _BottomColor ("Below Horizon", Color) = (0.56, 0.83, 1, 1)
        _SunColor ("Sun", Color) = (1, 0.97, 0.8, 1)
        _SunSize ("Sun Size", Float) = 0.035
    }

    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" "RenderPipeline" = "UniversalPipeline" }
        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _TopColor;
                half4 _HorizonColor;
                half4 _BottomColor;
                half4 _SunColor;
                float _SunSize;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.dir = v.positionOS.xyz;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 d = normalize(i.dir);
                half3 col = d.y >= 0.0
                    ? lerp(_HorizonColor.rgb, _TopColor.rgb, pow(saturate(d.y), 0.55))
                    : lerp(_HorizonColor.rgb, _BottomColor.rgb, saturate(-d.y * 4.0));

                float3 sunDir = _MainLightPosition.xyz;
                float s = dot(d, sunDir);
                half disk = step(1.0 - _SunSize, s);
                half glow = smoothstep(1.0 - _SunSize * 4.0, 1.0 - _SunSize, s) * 0.35;
                col = lerp(col, _SunColor.rgb, saturate(disk + glow));
                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
