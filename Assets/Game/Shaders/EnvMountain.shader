Shader "Snowpaw/Env Mountain"
{
    Properties
    {
        _SnowTex ("Snow", 2D) = "white" {}
        _RockTex ("Rock", 2D) = "gray" {}
        _SnowTiling ("Snow Tiling", Float) = 1.5
        _Detail ("Detail", Range(0, 1)) = 0.7
        _Brightness ("Brightness", Range(0, 2)) = 0.9
        _SnowSlope ("Snow Slope (lo,hi)", Vector) = (0.45, 0.88, 0, 0)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Cull Off
        ZWrite On

        Pass
        {
            Name "ForwardUnlit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_SnowTex); SAMPLER(sampler_SnowTex);
            TEXTURE2D(_RockTex); SAMPLER(sampler_RockTex);

            CBUFFER_START(UnityPerMaterial)
                float _SnowTiling;
                float _Detail;
                float _Brightness;
                float4 _SnowSlope;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD2;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
                float fogFactor : TEXCOORD1;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = v.uv;
                o.color = v.color;
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                // две октавы снега и две — камня: крупные пятна + мелкая фактура
                half3 snowA = SAMPLE_TEXTURE2D(_SnowTex, sampler_SnowTex, i.uv * _SnowTiling).rgb;
                half3 snowB = SAMPLE_TEXTURE2D(_SnowTex, sampler_SnowTex, i.uv * (_SnowTiling * 3.7h) + 0.13h).rgb;
                half3 rockA = SAMPLE_TEXTURE2D(_RockTex, sampler_RockTex, i.uv * (_SnowTiling * 0.75h)).rgb;
                half3 rockB = SAMPLE_TEXTURE2D(_RockTex, sampler_RockTex, i.uv * (_SnowTiling * 2.9h) + 0.37h).rgb;

                half3 snowT = snowA * (0.55h + 0.80h * snowB);
                half3 rockT = rockA * (0.45h + 1.10h * rockB) * 1.25h;

                // снег держится на пологих участках, крутые склоны — камень
                half slope = saturate(normalize(i.normalWS).y);
                half snow = smoothstep(_SnowSlope.x, _SnowSlope.y, slope);
                snow *= saturate(0.35h + 0.95h * i.color.a);

                // крупная пятнистость, чтобы склон не выглядел гладким
                half3 macro = SAMPLE_TEXTURE2D(_RockTex, sampler_RockTex, i.uv * 0.055h).rgb;
                half macroN = dot(macro, half3(0.30h, 0.50h, 0.20h));
                snow = saturate(snow + (macroN - 0.30h) * 0.85h);

                half3 detail = lerp(rockT, snowT, snow);

                // совсем мелкая крупа, чтобы поверхность не мылилась вблизи
                half3 fine = SAMPLE_TEXTURE2D(_SnowTex, sampler_SnowTex, i.uv * (_SnowTiling * 9.0h) + 0.61h).rgb;
                detail *= lerp(1.0h, fine * 1.7h, 0.30h);

                half3 c = i.color.rgb * (detail * (0.95h + 0.85h * _Detail) + (1.0h - _Detail) * 0.25h);
                c *= _Brightness;
                // ночная гора не должна уходить в HDR: иначе bloom выжигает кадр
                half peak = max(c.r, max(c.g, c.b));
                c *= min(1.0h, 0.55h / max(peak, 1e-4h));
                c = MixFog(c, i.fogFactor);
                return half4(c, 1.0h);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
