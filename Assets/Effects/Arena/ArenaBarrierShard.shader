// Glassy triangle shard for mesh particles. The mesh's UVs hold barycentric coordinates (u, v, 1 - u - v),
// which drive a translucent fill and a glowing edge. Particle color tints it and its alpha fades it.
// Output is premultiplied alpha.
Shader "LoneWolf/ArenaBarrierShard"
{
    Properties
    {
        [Header(Fill)]
        [Tooltip(Fill color of the shard.)]
        [HDR] _FillColor ("Fill Color", Color) = (1, 0.4, 0.05, 1)
        [Tooltip(Opacity of the shard fill.)]
        _FillAlpha ("Fill Alpha", Range(0, 1)) = 0.35

        [Header(Edges)]
        [Tooltip(Color of the edge glow away from the edge line.)]
        [HDR] _EdgeColor ("Edge Color", Color) = (1, 0.45, 0.06, 1)
        [Tooltip(Color at the edge line.)]
        [HDR] _EdgeHotColor ("Edge Hot Color", Color) = (1, 0.92, 0.7, 1)
        [Tooltip(Share of the distance from edge to center the glow reaches.)]
        _EdgeWidth ("Edge Glow Width", Range(0.01, 1)) = 0.45
        [Tooltip(Share of the distance from edge to center the hot line covers.)]
        _EdgeLineWidth ("Edge Line Width", Range(0, 1)) = 0.12
        [Tooltip(Brightness multiplier of the edge glow and line.)]
        _EdgeIntensity ("Edge Intensity", Float) = 3
        [Tooltip(Opacity of the edge glow and line.)]
        _EdgeAlpha ("Edge Alpha", Range(0, 1)) = 0.9
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }

            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _FillColor;
                half _FillAlpha;
                half4 _EdgeColor;
                half4 _EdgeHotColor;
                half _EdgeWidth;
                half _EdgeLineWidth;
                half _EdgeIntensity;
                half _EdgeAlpha;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.color = input.color;
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 bary = float3(input.uv, 1.0 - input.uv.x - input.uv.y);

                // 0 at an edge, 1 at the center.
                float edgeDistance = saturate(min(bary.x, min(bary.y, bary.z)) * 3.0);
                float pixel = max(fwidth(edgeDistance), 1e-4);

                float glow = saturate(1.0 - edgeDistance / _EdgeWidth);
                glow *= glow;
                float edgeLine = 1.0 - smoothstep(_EdgeLineWidth - pixel, _EdgeLineWidth + pixel, edgeDistance);
                half edge = half(max(glow, edgeLine));

                half3 color = _FillColor.rgb * _FillAlpha;
                color += lerp(_EdgeColor.rgb, _EdgeHotColor.rgb, half(edgeLine)) * edge * _EdgeIntensity;
                half alpha = saturate(_FillAlpha + edge * _EdgeAlpha * (1.0h - _FillAlpha));

                color *= input.color.rgb;
                half fade = input.color.a;
                return half4(color * fade, alpha * fade);
            }
            ENDHLSL
        }
    }
}
