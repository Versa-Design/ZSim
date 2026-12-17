// Demo sea for the procedural world (a cheap animated surface on mobile): three vertex waves,
// fine ripples in the fragment, Lambert + Blinn-Phong from the main light, Fresnel blend towards the sky colour,
// URP fog. Hand-written ShaderLab/HLSL on purpose (shaders as text).
Shader "ZSim/Demo/Sea"
{
    Properties
    {
        _DeepColor ("Deep colour", Color) = (0.02, 0.16, 0.30, 1)
        _ShallowColor ("Shallow colour", Color) = (0.05, 0.40, 0.52, 1)
        _SkyColor ("Reflected sky", Color) = (0.62, 0.76, 0.92, 1)
        _WaveHeight ("Wave height (m)", Float) = 0.22
        _WaveLength ("Wave length (m)", Float) = 16
        _WaveSpeed ("Wave speed", Float) = 1.0
        _Shininess ("Specular power", Float) = 160
        _SpecStrength ("Specular strength", Float) = 0.9
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
            float4 _DeepColor;
            float4 _ShallowColor;
            float4 _SkyColor;
            float _WaveHeight;
            float _WaveLength;
            float _WaveSpeed;
            float _Shininess;
            float _SpecStrength;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float fogFactor : TEXCOORD2;
            };

            void addWave(float2 p, float2 dir, float k, float phase, float amp, inout float h, inout float2 grad)
            {
                float a = dot(p, dir) * k + phase;
                h += amp * sin(a);
                grad += amp * k * cos(a) * dir;
            }

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 posWS = TransformObjectToWorld(v.positionOS.xyz);
                float t = _Time.y * _WaveSpeed;
                float k = 6.2831853 / max(_WaveLength, 0.5);
                float h = 0.0;
                float2 grad = 0.0;
                addWave(posWS.xz, normalize(float2(1.0, 0.35)), k, t, _WaveHeight, h, grad);
                addWave(posWS.xz, normalize(float2(-0.45, 1.0)), k * 1.7, t * 1.35, _WaveHeight * 0.5, h, grad);
                addWave(posWS.xz, normalize(float2(0.7, -0.6)), k * 3.1, t * 1.9, _WaveHeight * 0.25, h, grad);
                posWS.y += h;
                o.normalWS = normalize(float3(-grad.x, 1.0, -grad.y));
                o.positionWS = posWS;
                o.positionHCS = TransformWorldToHClip(posWS);
                o.fogFactor = ComputeFogFactor(o.positionHCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float t = _Time.y * _WaveSpeed;
                float2 p = i.positionWS.xz;
                float3 n = i.normalWS;
                n.xz += 0.05 * float2(sin(p.x * 1.7 + t * 2.1) + sin(p.y * 2.3 - t * 1.7), sin(p.y * 1.9 + t * 1.3) + sin(p.x * 2.9 - t * 2.3));
                n = normalize(n);

                Light light = GetMainLight();
                float3 viewDir = normalize(GetCameraPositionWS() - i.positionWS);
                float ndotl = saturate(dot(n, light.direction));
                float fresnel = pow(1.0 - saturate(dot(n, viewDir)), 3.0);
                float3 water = lerp(_DeepColor.rgb, _ShallowColor.rgb, saturate(0.35 + 0.65 * ndotl));
                float3 color = lerp(water, _SkyColor.rgb, fresnel * 0.85) * light.color * (0.45 + 0.55 * ndotl);
                float3 halfDir = normalize(light.direction + viewDir);
                float spec = pow(saturate(dot(n, halfDir)), _Shininess) * _SpecStrength;
                color += spec * light.color;
                color = MixFog(color, i.fogFactor);
                return half4(color, 1.0);
            }
            ENDHLSL
        }
    }
}
