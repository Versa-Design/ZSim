// Rider gear (helmets first): one draw call per item. Each vertex says which paint it takes
// (uv0.x: 0 = its own vertex colour, 1 = _ShellColor, 2 = _StripeColor, 3 = _BandColor), how smooth it is (uv0.y)
// and its baked ambient occlusion (uv0.z). Lighting: wrapped diffuse from the main light with its shadows, the ambient
// probe and screen-space occlusion, a GGX highlight and a Fresnel reflection of the ambient probe, so a glossy shell
// reads glossy and the foam liner stays matte without textures or reflection probes. Hand-written like the world
// shaders, multi_compile only, so it ships from the Resources folder and materials are made at run time.
Shader "ZSim/Rider/Paint"
{
    Properties
    {
        _ShellColor ("Shell", Color) = (0.95, 0.95, 0.95, 1)
        _StripeColor ("Stripe", Color) = (0.78, 0.06, 0.18, 1)
        _BandColor ("Band", Color) = (0.06, 0.06, 0.07, 1)
        _Wrap ("Light wrap", Range(0, 1)) = 0.1
        _Reflection ("Reflection strength", Range(0, 2)) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
        half4 _ShellColor;
        half4 _StripeColor;
        half4 _BandColor;
        half _Wrap;
        half _Reflection;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
                float4 paint : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half3 albedo : TEXCOORD2;
                half2 surface : TEXCOORD3;
                half fogFactor : TEXCOORD4;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                // Vertex colours are authored as sRGB values; material colours arrive linear already.
                #ifdef UNITY_COLORSPACE_GAMMA
                half3 own = v.color.rgb;
                #else
                half3 own = SRGBToLinear(v.color.rgb);
                #endif
                half paint = v.paint.x;
                o.albedo = paint < 0.5 ? own : paint < 1.5 ? _ShellColor.rgb : paint < 2.5 ? _StripeColor.rgb : _BandColor.rgb;
                o.surface = half2(v.paint.y, v.paint.z);
                o.positionHCS = TransformWorldToHClip(o.positionWS);
                o.fogFactor = ComputeFogFactor(o.positionHCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half3 n = normalize(i.normalWS);
                half3 v = SafeNormalize(_WorldSpaceCameraPos - i.positionWS);
                half smoothness = i.surface.x;
                half ao = i.surface.y;
                half roughness = max(0.02, (1.0 - smoothness) * (1.0 - smoothness));

                Light light = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half3 l = light.direction;
                half ndl = dot(n, l);
                half diffuse = saturate((ndl + _Wrap) / (1.0 + _Wrap));
                half3 ambient = max(SampleSH(n), 0.0) * ao;
                half directOcclusion = 1.0;
                #if defined(_SCREEN_SPACE_OCCLUSION)
                AmbientOcclusionFactor occlusion = GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(i.positionHCS));
                ambient *= occlusion.indirectAmbientOcclusion;
                directOcclusion = occlusion.directAmbientOcclusion;
                #endif
                half3 direct = light.color * (light.shadowAttenuation * directOcclusion);

                // GGX highlight on a dielectric (F0 = 0.04), URP's simplified visibility term.
                half3 h = SafeNormalize(l + v);
                half ndh = saturate(dot(n, h));
                half ldh = saturate(dot(l, h));
                half r2 = roughness * roughness;
                half d = ndh * ndh * (r2 - 1.0) + 1.0;
                half specular = r2 / (PI * d * d + 1e-4) / (max(0.1, ldh * ldh) * (roughness * 4.0 + 2.0));
                half fresnelL = 0.04 + 0.96 * pow(1.0 - ldh, 5.0);
                half3 highlight = direct * (specular * fresnelL * saturate(ndl));

                // The surroundings mirrored by a smooth surface: the ambient probe in the reflected direction.
                half ndv = saturate(dot(n, v));
                half fresnelV = (0.04 + 0.96 * pow(1.0 - ndv, 5.0)) * smoothness * smoothness;
                half3 reflected = max(SampleSH(reflect(-v, n)), 0.0) * (fresnelV * ao * _Reflection);

                half3 color = i.albedo * (ambient + direct * diffuse) * (1.0 - fresnelV) + highlight + reflected;
                color = MixFog(color, i.fogFactor);
                return half4(color, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            Cull Off
            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            float4 vert(Attributes v) : SV_POSITION
            {
                float3 positionWS = TransformObjectToWorld(v.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(v.normalOS);
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, _LightDirection));
                #if UNITY_REVERSED_Z
                positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return positionCS;
            }

            half4 frag() : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            Cull Back
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            float4 vert(float4 positionOS : POSITION) : SV_POSITION
            {
                return TransformObjectToHClip(positionOS.xyz);
            }

            half4 frag() : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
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
                float4 positionHCS : SV_POSITION;
                half3 normalWS : TEXCOORD0;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionHCS = TransformObjectToHClip(v.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                return half4(normalize(i.normalWS), 0.0);
            }
            ENDHLSL
        }
    }
}
