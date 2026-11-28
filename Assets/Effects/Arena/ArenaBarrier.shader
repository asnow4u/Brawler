// Translucent energy field of world-space XY triangles. A base grid of equilateral triangles is split by
// midpoint subdivision up to two levels, chosen per triangle by hash. Each triangle has a faceted fill,
// glowing edges and its own shimmer. Raise and lower timings scale each triangle about its own centroid
// and fade it. Impacts flash the triangles near a point and send a ripple ring outward through them, both by
// world-space distance from the point to each triangle's centroid. Holes remove the triangles within a radius
// of a point and flip them back in from the hole's edge toward its center. Output is premultiplied alpha.
Shader "LoneWolf/ArenaBarrier"
{
    Properties
    {
        [Header(Fill)]
        [Tooltip(Fill color of the triangles.)]
        [HDR] _FillColor ("Fill Color", Color) = (1, 0.36, 0.04, 1)
        [Tooltip(Opacity of the triangle fill.)]
        _FillAlpha ("Fill Alpha", Range(0, 1)) = 0.16

        [Header(Edges)]
        [Tooltip(Color of the edge glow away from the edge line.)]
        [HDR] _EdgeColor ("Edge Color", Color) = (1, 0.42, 0.05, 1)
        [Tooltip(Color at the edge line.)]
        [HDR] _EdgeHotColor ("Edge Hot Color", Color) = (1, 0.9, 0.65, 1)
        [Tooltip(Distance the edge glow reaches into each triangle in world units.)]
        _EdgeWidth ("Edge Glow Width", Float) = 0.14
        [Tooltip(Width of the hot edge line inside each triangle in world units.)]
        _EdgeLineWidth ("Edge Line Width", Float) = 0.025
        [Tooltip(Brightness multiplier of the edge glow and line.)]
        _EdgeIntensity ("Edge Intensity", Float) = 2.5
        [Tooltip(Opacity of the edge glow and line.)]
        _EdgeAlpha ("Edge Alpha", Range(0, 1)) = 0.85

        [Header(Triangles)]
        [Tooltip(Side length of the large triangles in world units.)]
        _TriangleSize ("Triangle Size", Float) = 2.5
        [Tooltip(Chance a large triangle splits into 4.)]
        _SubdivideChance ("Subdivide Chance", Range(0, 1)) = 0.45
        [Tooltip(Chance a triangle from the first split splits into 4 again.)]
        _SubdivideChance2 ("Second Subdivide Chance", Range(0, 1)) = 0.3

        [Header(Facets)]
        [Tooltip(Per triangle brightness spread.)]
        _FacetBrightness ("Facet Brightness Variation", Range(0, 1)) = 0.3
        [Tooltip(Color the fill tints toward per triangle.)]
        [HDR] _FacetTintColor ("Facet Tint Color", Color) = (1, 0.68, 0.22, 1)
        [Tooltip(Per triangle amount of tint toward the facet tint color.)]
        _FacetTint ("Facet Tint Variation", Range(0, 1)) = 0.35

        [Header(Shimmer)]
        [Tooltip(Base shimmer pulse rate in radians per second. Each triangle runs at 0.5 to 1.5 times this.)]
        _ShimmerSpeed ("Shimmer Speed", Float) = 1.6
        [Tooltip(Brightness swing of the shimmer pulse.)]
        _ShimmerAmount ("Shimmer Amount", Range(0, 1)) = 0.3

        [Header(Impacts)]
        [Tooltip(Color the triangles flash toward at an impact.)]
        [HDR] _FlashColor ("Flash Color", Color) = (1, 0.88, 0.55, 1)
        [Tooltip(Color of the triangles lit by an impact ripple.)]
        [HDR] _RippleColor ("Ripple Color", Color) = (1, 0.55, 0.12, 1)
        [Tooltip(Share of impact light on the triangle faces. The rest follows the edge glow.)]
        _ImpactFillAmount ("Impact Fill Amount", Range(0, 1)) = 0.45
        [Tooltip(Per triangle spread of ripple brightness.)]
        _RippleVariation ("Ripple Variation", Range(0, 1)) = 0.35

        [HideInInspector] _HoleTiming ("Hole Timing", Vector) = (0.6, 0.15, 0.05, 0)
        [HideInInspector] _RaiseTiming ("Raise Timing", Vector) = (1, 1, 0.1, 0)
        [HideInInspector] _LowerTiming ("Lower Timing", Vector) = (0, 1, 0.1, 0)
        [HideInInspector] _Sweep ("Sweep", Vector) = (0, 1, 0, 1)
        [HideInInspector] _SweepLength ("Sweep Length", Float) = 1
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
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _FillColor;
                half _FillAlpha;
                half4 _EdgeColor;
                half4 _EdgeHotColor;
                float _EdgeWidth;
                float _EdgeLineWidth;
                half _EdgeIntensity;
                half _EdgeAlpha;
                float _TriangleSize;
                half _SubdivideChance;
                half _SubdivideChance2;
                half _FacetBrightness;
                half4 _FacetTintColor;
                half _FacetTint;
                float _ShimmerSpeed;
                half _ShimmerAmount;
                // x elapsed seconds, y total duration, z per triangle duration, w per triangle start jitter.
                float4 _RaiseTiming;
                float4 _LowerTiming;
                // x center X, y half width of the top span, z bottom Y of the side walls, w side height below the top span.
                float4 _Sweep;
                float _SweepLength;
                half4 _FlashColor;
                half4 _RippleColor;
                half _ImpactFillAmount;
                half _RippleVariation;
                // x reseal duration, y per triangle duration, z per triangle start jitter.
                float4 _HoleTiming;
            CBUFFER_END

            #define MAX_IMPACTS 4
            #define MAX_HOLES 3

            // xy point, z age in seconds.
            float4 _ImpactPoints[MAX_IMPACTS];
            // x brightness, y radius, z duration. Duration 0 is an empty slot.
            float4 _ImpactFlash[MAX_IMPACTS];
            // x final radius, y duration, z ring width, w brightness. Duration 0 is an empty slot.
            float4 _ImpactRipple[MAX_IMPACTS];
            // xy point, z age in seconds, w radius. Radius 0 is an empty slot.
            float4 _Holes[MAX_HOLES];

            static const float Sqrt3 = 1.7320508;
            static const float HashScale = 1.0 / 4294967295.0;

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                return output;
            }

            uint3 Pcg3d(uint3 v)
            {
                v = v * 1664525u + 1013904223u;
                v.x += v.y * v.z;
                v.y += v.z * v.x;
                v.z += v.x * v.y;
                v ^= v >> 16u;
                v.x += v.y * v.z;
                v.y += v.z * v.x;
                v.z += v.x * v.y;
                return v;
            }

            float3 ToUnit(uint3 v)
            {
                return float3(v) * HashScale;
            }

            // Lattice coordinates (along the X axis and the 60 degree axis) to world XY.
            float2 LatticeToWorld(float2 lattice, float size)
            {
                return float2((lattice.x + lattice.y * 0.5) * size, lattice.y * size * Sqrt3 * 0.5);
            }

            // Distance along the sweep path: up the side walls from their bottom, then along the top span
            // from either end toward the center.
            float SweepDistance(float2 point2)
            {
                float dx = abs(point2.x - _Sweep.x);
                if (dx > _Sweep.y)
                    return point2.y - _Sweep.z;

                return _Sweep.w + (_Sweep.y - dx);
            }

            // 0 to 1 progress of one triangle's window.
            float WindowProgress(float elapsed, float start, float window)
            {
                return saturate((elapsed - start) / max(window, 1e-4));
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 p = input.positionWS.xy;
                float pixel = max(length(fwidth(p)) * 0.7071, 1e-5);

                float size = max(_TriangleSize, 1e-3);
                float rowHeight = size * Sqrt3 * 0.5;

                // Base triangle and barycentric coordinates.
                float latticeV = p.y / rowHeight;
                float latticeU = p.x / size - latticeV * 0.5;
                float2 cell = floor(float2(latticeU, latticeV));
                float2 f = float2(latticeU, latticeV) - cell;
                uint upper = (f.x + f.y > 1.0) ? 1u : 0u;

                float3 bary;
                float2 va, vb, vc;
                if (upper == 1u)
                {
                    bary = float3(f.x + f.y - 1.0, 1.0 - f.x, 1.0 - f.y);
                    va = LatticeToWorld(cell + float2(1, 1), size);
                    vb = LatticeToWorld(cell + float2(0, 1), size);
                    vc = LatticeToWorld(cell + float2(1, 0), size);
                }
                else
                {
                    bary = float3(1.0 - f.x - f.y, f.x, f.y);
                    va = LatticeToWorld(cell, size);
                    vb = LatticeToWorld(cell + float2(1, 0), size);
                    vc = LatticeToWorld(cell + float2(0, 1), size);
                }

                int2 cellIndex = (int2)cell;
                uint3 seed = Pcg3d(uint3(uint(cellIndex.x), uint(cellIndex.y), upper));
                float height = rowHeight;
                bool splitting = true;

                // Midpoint subdivision: the point's child triangle replaces the triangle when the hash passes.
                [unroll]
                for (uint level = 0u; level < 2u; level++)
                {
                    float chance = level == 0u ? _SubdivideChance : _SubdivideChance2;
                    splitting = splitting && ToUnit(seed).x < chance;

                    if (splitting)
                    {
                        float2 mab = (va + vb) * 0.5;
                        float2 mbc = (vb + vc) * 0.5;
                        float2 mca = (vc + va) * 0.5;
                        uint child;

                        if (bary.x > 0.5)
                        {
                            bary = float3(bary.x * 2.0 - 1.0, bary.y * 2.0, bary.z * 2.0);
                            vb = mab;
                            vc = mca;
                            child = 1u;
                        }
                        else if (bary.y > 0.5)
                        {
                            bary = float3(bary.x * 2.0, bary.y * 2.0 - 1.0, bary.z * 2.0);
                            va = mab;
                            vc = mbc;
                            child = 2u;
                        }
                        else if (bary.z > 0.5)
                        {
                            bary = float3(bary.x * 2.0, bary.y * 2.0, bary.z * 2.0 - 1.0);
                            va = mca;
                            vb = mbc;
                            child = 3u;
                        }
                        else
                        {
                            bary = 1.0 - bary * 2.0;
                            va = mbc;
                            vb = mca;
                            vc = mab;
                            child = 4u;
                        }

                        height *= 0.5;
                        seed = Pcg3d(seed + uint3(child, level + 1u, 0x9E3779B9u));
                    }
                }

                float3 randA = ToUnit(Pcg3d(seed.zxy + 0x85EBCA6Bu));
                float3 randB = ToUnit(Pcg3d(seed.yzx + 0xC2B2AE35u));
                float2 triCenter = (va + vb + vc) / 3.0;

                // Raise: start time follows the sweep, plus jitter.
                float raiseSpread = max(_RaiseTiming.y - _RaiseTiming.z - _RaiseTiming.w, 0.0);
                float sweep01 = saturate(SweepDistance(triCenter) / max(_SweepLength, 1e-3));
                float raiseStart = sweep01 * raiseSpread + randB.x * _RaiseTiming.w;
                float raiseT = WindowProgress(_RaiseTiming.x, raiseStart, _RaiseTiming.z);

                // Lower: start time is jitter only.
                float lowerJitter = min(_LowerTiming.w, max(_LowerTiming.y - _LowerTiming.z, 0.0));
                float lowerStart = randB.y * lowerJitter;
                float lowerT = WindowProgress(_LowerTiming.x, lowerStart, _LowerTiming.z);

                float raiseInv = 1.0 - raiseT;
                float scale = (1.0 - raiseInv * raiseInv * raiseInv) * (1.0 - lowerT * lowerT);
                float fade = raiseT * (1.0 - lowerT);

                // Holes: triangles inside the radius are gone at age 0 and flip back in from the edge inward.
                float resealSpread = max(_HoleTiming.x - _HoleTiming.y - _HoleTiming.z, 0.0);

                [unroll]
                for (int h = 0; h < MAX_HOLES; h++)
                {
                    float4 hole = _Holes[h];
                    float holeDistance = distance(triCenter, hole.xy) / max(hole.w, 1e-4);

                    if (hole.w > 0.0 && holeDistance < 1.0)
                    {
                        float resealStart = (1.0 - holeDistance) * resealSpread + randB.x * _HoleTiming.z;
                        float resealT = WindowProgress(hole.z, resealStart, _HoleTiming.y);
                        float resealInv = 1.0 - resealT;
                        scale *= 1.0 - resealInv * resealInv * resealInv;
                        fade *= resealT;
                    }
                }

                clip(scale - 1e-3);

                // Barycentric coordinates relative to the triangle scaled about its centroid.
                float3 scaledBary = (bary - 1.0 / 3.0) / scale + 1.0 / 3.0;
                float edgeDistance = min(scaledBary.x, min(scaledBary.y, scaledBary.z)) * height * scale;

                float fullSize = step(0.999, scale);
                float coverage = saturate(edgeDistance / pixel + 0.5 + fullSize);

                // Facet variation and shimmer.
                half brightness = 1.0h + (half(randA.x) * 2.0h - 1.0h) * _FacetBrightness;
                half shimmer = 1.0h + _ShimmerAmount * half(sin(_Time.y * _ShimmerSpeed * lerp(0.5, 1.5, randA.z) + randB.z * TWO_PI));
                half3 fillTint = lerp(_FillColor.rgb, _FacetTintColor.rgb, half(randA.y) * _FacetTint);

                half fillAlpha = saturate(_FillAlpha * brightness * shimmer);
                half3 color = fillTint * brightness * fillAlpha;

                // Edge glow and hot line.
                float glow = saturate(1.0 - edgeDistance / max(_EdgeWidth, 1e-4));
                glow *= glow;
                float edgeLine = 1.0 - smoothstep(_EdgeLineWidth - pixel, _EdgeLineWidth + pixel, edgeDistance);
                half edge = half(max(glow, edgeLine));
                half3 edgeColor = lerp(_EdgeColor.rgb, _EdgeHotColor.rgb, half(edgeLine));
                color += edgeColor * edge * _EdgeIntensity * lerp(1.0h, shimmer, 0.5h);

                half edgeAlpha = edge * _EdgeAlpha;
                half alpha = saturate(fillAlpha + edgeAlpha * (1.0h - fillAlpha));

                // Impacts: flash falls off with distance and age; the ripple ring lights triangles it passes.
                float flash = 0.0;
                float ripple = 0.0;

                [unroll]
                for (int i = 0; i < MAX_IMPACTS; i++)
                {
                    float4 impactPoint = _ImpactPoints[i];
                    float4 impactFlash = _ImpactFlash[i];
                    float4 impactRipple = _ImpactRipple[i];
                    float impactDistance = distance(triCenter, impactPoint.xy);
                    float age = impactPoint.z;

                    if (impactFlash.z > 0.0 && age < impactFlash.z)
                    {
                        float flashInv = 1.0 - age / impactFlash.z;
                        float falloff = saturate(1.0 - impactDistance / max(impactFlash.y, 1e-3));
                        flash += impactFlash.x * flashInv * flashInv * falloff;
                    }

                    if (impactRipple.y > 0.0 && age < impactRipple.y)
                    {
                        float rippleT = age / impactRipple.y;
                        float rippleInv = 1.0 - rippleT;
                        float ringRadius = impactRipple.x * (1.0 - rippleInv * rippleInv);
                        float ring = saturate(1.0 - abs(impactDistance - ringRadius) / max(impactRipple.z, 1e-3));
                        ripple += impactRipple.w * ring * rippleInv;
                    }
                }

                ripple *= 1.0 + (randA.x * 2.0 - 1.0) * _RippleVariation;

                half impactFace = _ImpactFillAmount + (1.0h - _ImpactFillAmount) * edge;
                half3 impactLight = (_FlashColor.rgb * half(flash) + _RippleColor.rgb * half(ripple)) * impactFace;
                color += impactLight;
                alpha = saturate(alpha + half(flash + ripple) * impactFace * 0.5h);

                half visible = half(fade * coverage);
                return half4(color * visible, alpha * visible);
            }
            ENDHLSL
        }
    }
}
