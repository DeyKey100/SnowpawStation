Shader "Snowpaw/Interactable Outline"
{
    Properties
    {
        _BaseColor ("Color", Color) = (1, 0.9, 0.22, 1)
        _LineWidthPx ("Line Width (px at 1080p)", Float) = 1.6
        _DepthBias ("Depth Bias (m)", Float) = 0.012
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float _LineWidthPx;
                float _DepthBias;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 face1PtOS : NORMAL;
                float4 face2PtAndSide : TANGENT;
                float4 otherAndSign : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float distSide : TEXCOORD0;
                float halfWidthPx : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.distSide = 0.0;
                output.halfWidthPx = 0.5;

                float3 posWS = TransformObjectToWorld(input.positionOS);
                float3 otherWS = TransformObjectToWorld(input.otherAndSign.xyz);
                float3 edgeAB = (otherWS - posWS) * input.otherAndSign.w;
                float3 n1WS = cross(edgeAB, TransformObjectToWorld(input.face1PtOS) - posWS);
                float3 n2WS = cross(edgeAB, TransformObjectToWorld(input.face2PtAndSide.xyz) - posWS);

                float3 midViewDir = GetWorldSpaceViewDir(0.5 * (posWS + otherWS));
                if (dot(n1WS, midViewDir) <= 0.0 && dot(n2WS, midViewDir) <= 0.0)
                {
                    output.positionCS = float4(0.0, 0.0, 0.0, 0.0);
                    return output;
                }

                float3 viewPos = GetWorldSpaceViewDir(posWS);
                float3 viewOther = GetWorldSpaceViewDir(otherWS);
                float3 dirPos = dot(viewPos, viewPos) > 1e-6 ? normalize(viewPos) : float3(0.0, 0.0, 1.0);
                float3 dirOther = dot(viewOther, viewOther) > 1e-6 ? normalize(viewOther) : float3(0.0, 0.0, 1.0);

                float4 clipPos = TransformWorldToHClip(posWS + dirPos * _DepthBias);
                float4 clipOther = TransformWorldToHClip(otherWS + dirOther * _DepthBias);
                if (clipPos.w <= 1e-4 || clipOther.w <= 1e-4)
                {
                    output.positionCS = float4(0.0, 0.0, 0.0, 0.0);
                    return output;
                }

                float2 ndcPos = clipPos.xy / clipPos.w;
                float2 ndcOther = clipOther.xy / clipOther.w;
                float2 deltaPx = (ndcOther - ndcPos) * (0.5 * _ScreenParams.xy);
                float lenPx = length(deltaPx);
                float2 dir = lenPx > 1e-3 ? (deltaPx / lenPx) : float2(1.0, 0.0);
                float2 perp = float2(-dir.y, dir.x);

                float resScale = max(0.75, _ScreenParams.y / 1080.0);
                float halfWidthPx = 0.5 * _LineWidthPx * resScale;
                float quadHalfPx = halfWidthPx + 0.5;
                float2 offsetPx = perp * (input.face2PtAndSide.w * quadHalfPx) - dir * halfWidthPx;
                clipPos.xy += (offsetPx * (2.0 / _ScreenParams.xy)) * clipPos.w;

                output.positionCS = clipPos;
                output.distSide = input.face2PtAndSide.w * quadHalfPx;
                output.halfWidthPx = halfWidthPx;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half aa = saturate(input.halfWidthPx + 0.5 - abs(input.distSide));
                return half4(_BaseColor.rgb, saturate(_BaseColor.a * aa));
            }
            ENDHLSL
        }
    }
}
