// Scrap Circuit toon shader (URP). Cel bands + halftone shadow edge + rim + HDR emissive + hit flash,
// with an inverted-hull ink outline. Lighting comes from globals set by RenderSetup (no URP light loop),
// which keeps the look identical on every stage and the shader simple and robust.
Shader "ScrapCircuit/Toon"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (1,1,1,1)
        _ShadeColor ("Shade Tint", Color) = (0.55,0.5,0.75,1)
        [HDR] _EmissionColor ("Emission (HDR)", Color) = (0,0,0,1)
        _RimColor ("Rim Color", Color) = (1,1,1,1)
        _RimPower ("Rim Power", Range(0.5, 8)) = 3
        _RimStrength ("Rim Strength", Range(0, 1)) = 0.35
        _BandEdge ("Light/Shadow Edge", Range(-1, 1)) = 0.05
        _HalftoneScale ("Halftone Dots Per Screen Height", Float) = 110
        _HalftoneWidth ("Halftone Band Width", Range(0, 1)) = 0.35
        _OutlineWidth ("Outline Width (m)", Float) = 0.02
        _OutlineColor ("Outline Color", Color) = (0.05,0.04,0.08,1)
        _Flash ("Flash Color (a = amount)", Color) = (1,1,1,0)
        _Alpha ("Alpha", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half4 _ShadeColor;
            half4 _EmissionColor;
            half4 _RimColor;
            half _RimPower;
            half _RimStrength;
            half _BandEdge;
            float _HalftoneScale;
            half _HalftoneWidth;
            float _OutlineWidth;
            half4 _OutlineColor;
            half4 _Flash;
            half _Alpha;
        CBUFFER_END

        float4 _SCLightDir;     // world-space direction TOWARD the light (xyz)
        half4 _SCLightColor;
        half4 _SCAmbient;
        ENDHLSL

        Pass
        {
            Name "ToonForward"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float3 viewWS : TEXCOORD1;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 posWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(posWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.viewWS = _WorldSpaceCameraPos.xyz - posWS;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normalWS);
                float3 l = normalize(_SCLightDir.xyz + float3(0.0001, 0.0001, 0.0001));
                float3 v = normalize(i.viewWS);
                half ndl = dot(n, l);

                // Halftone: dots grow as the surface turns away from the light, inside a band around the edge.
                float2 sp = i.positionCS.xy / _ScreenParams.y * _HalftoneScale;
                float2 rot = float2(sp.x * 0.7071 - sp.y * 0.7071, sp.x * 0.7071 + sp.y * 0.7071);
                float dotDist = length(frac(rot) - 0.5) * 1.4142;
                half t = saturate((ndl - _BandEdge) / max(_HalftoneWidth, 0.001) + 0.5);
                half lit = step(1.0 - t, dotDist * 0.999 + t * 0.001);
                lit = lerp(lit, 1.0, step(0.999, t));
                lit = lerp(0.0, lit, step(0.001, t));

                half3 lightCol = _BaseColor.rgb * _SCLightColor.rgb;
                half3 shadeCol = _BaseColor.rgb * _ShadeColor.rgb * (_SCAmbient.rgb + 0.35);
                half3 col = lerp(shadeCol, lightCol, lit);

                // Hard specular-ish highlight band and rim.
                half hi = step(0.92, ndl);
                col += hi * 0.12 * _SCLightColor.rgb;
                half rim = pow(saturate(1.0 - dot(n, v)), _RimPower);
                col += step(0.5, rim) * _RimStrength * _RimColor.rgb * saturate(ndl + 0.6);

                col += _EmissionColor.rgb;
                col = lerp(col, _Flash.rgb, _Flash.a);
                return half4(col, _Alpha);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Outline"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Front
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float3 smoothNormalOS : TEXCOORD3;   // baked by MeshUtil.BakeOutlineNormals (zero if not baked)
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 nOS = dot(v.smoothNormalOS, v.smoothNormalOS) > 0.0001 ? v.smoothNormalOS : v.normalOS;
                float3 posWS = TransformObjectToWorld(v.positionOS.xyz);
                float3 nWS = TransformObjectToWorldNormal(nOS);
                // Keep the line roughly constant on screen: scale with distance to the camera.
                float dist = distance(_WorldSpaceCameraPos.xyz, posWS);
                posWS += nWS * _OutlineWidth * clamp(dist * 0.1, 0.5, 4.0);
                o.positionCS = TransformWorldToHClip(posWS);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half3 col = lerp(_OutlineColor.rgb, _Flash.rgb, _Flash.a * 0.6);
                return half4(col, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask 0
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
    }
    FallBack Off
}
