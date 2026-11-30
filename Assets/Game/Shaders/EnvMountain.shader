Shader "Snowpaw/Env Mountain"
{
    Properties
    {
        _SnowTex ("Snow", 2D) = "white" {}
        _RockTex ("Rock", 2D) = "gray" {}
        _SnowTiling ("Snow Tiling", Float) = 0.55
        _Detail ("Detail", Range(0, 1)) = 0.62
        _Brightness ("Brightness", Range(0, 2)) = 1.0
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
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
                float fogFactor : TEXCOORD1;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv;
                o.color = v.color;
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half3 snow = SAMPLE_TEXTURE2D(_SnowTex, sampler_SnowTex, i.uv * _SnowTiling).rgb;
                half3 rock = SAMPLE_TEXTURE2D(_RockTex, sampler_RockTex, i.uv).rgb;

                half mask = saturate(i.color.a);
                half3 detail = lerp(rock, snow, mask);

                half3 c = i.color.rgb * (detail * (1.0h + 1.15h * _Detail) + (1.0h - _Detail) * 0.55h);
                c *= _Brightness;
                c = MixFog(c, i.fogFactor);
                return half4(c, 1.0h);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
