// Sky of the generated world: a zenith-to-horizon gradient that warms towards the sun, a sun disc with a soft glow
// and one layer of drifting clouds from value noise, lit from the sun's side. Replaces the photographic HDRI, whose
// pylons and trees at the horizon do not belong to the world (finding F7). The sun
// direction comes from the material (WorldSky sets it from the scene's sun), so the shader does not depend on
// per-camera light constants. The disc is never a hard white circle.
Shader "ZSim/World/Sky"
{
    Properties
    {
        _Zenith ("Zenith", Color) = (0.17, 0.36, 0.72, 1)
        _Horizon ("Horizon", Color) = (0.72, 0.82, 0.92, 1)
        _SunTint ("Glow towards the sun", Color) = (1.0, 0.8, 0.55, 1)
        _SunColor ("Sun disc", Color) = (1.0, 0.93, 0.8, 1)
        _CloudLit ("Cloud, lit", Color) = (1.0, 0.97, 0.92, 1)
        _CloudShade ("Cloud, shade", Color) = (0.6, 0.65, 0.76, 1)
        _SunDir ("Direction to the sun", Vector) = (0.3, 0.3, 0.9, 0)
        _Coverage ("Cloud cover", Range(0, 1)) = 0.42
        _CloudScale ("Cloud scale", Float) = 0.9
        _CloudSpeed ("Cloud speed", Float) = 0.006
        _Exposure ("Exposure", Float) = 1.0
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
            // Low and Medium draw the clouds from three octaves of noise instead of five.
            #pragma multi_compile_local _ ZSIM_SKY_LITE
            #if defined(ZSIM_SKY_LITE)
                #define SKY_OCTAVES 3
                // Rescales the shorter sum to the five-octave range, so the cover stays the same.
                #define SKY_GAIN (0.96875 / 0.875)
            #else
                #define SKY_OCTAVES 5
                #define SKY_GAIN 1.0
            #endif
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
            half4 _Zenith;
            half4 _Horizon;
            half4 _SunTint;
            half4 _SunColor;
            half4 _CloudLit;
            half4 _CloudShade;
            float4 _SunDir;
            float _Coverage;
            float _CloudScale;
            float _CloudSpeed;
            float _Exposure;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 direction : TEXCOORD0;
            };

            float hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float valueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = hash21(i);
                float b = hash21(i + float2(1.0, 0.0));
                float c = hash21(i + float2(0.0, 1.0));
                float d = hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            float fbm(float2 p)
            {
                float sum = 0.0;
                float amplitude = 0.5;
                [unroll]
                for (int octave = 0; octave < SKY_OCTAVES; octave++)
                {
                    sum += amplitude * valueNoise(p);
                    p = float2(p.x * 1.6 - p.y * 1.2, p.x * 1.2 + p.y * 1.6) + 17.3;
                    amplitude *= 0.5;
                }

                return sum * SKY_GAIN;
            }

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionHCS = TransformObjectToHClip(v.positionOS.xyz);
                o.direction = v.positionOS.xyz;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 d = normalize(i.direction);
                float3 sunDir = normalize(_SunDir.xyz);
                float up = d.y;
                float t = saturate(up);

                // Gradient, warmer near the horizon on the sun's side.
                float3 sky = lerp(_Zenith.rgb, _Horizon.rgb, pow(1.0 - t, 3.2));
                float2 flatView = normalize(d.xz + 1e-5);
                float2 flatSun = normalize(sunDir.xz + 1e-5);
                float towardsSun = saturate(dot(flatView, flatSun) * 0.5 + 0.5);
                float warm = pow(towardsSun, 3.0) * pow(1.0 - t, 4.5);
                sky = lerp(sky, _SunTint.rgb, warm * 0.8);

                // Sun: a small bright disc inside two soft glows.
                float sd = saturate(dot(d, sunDir));
                float disc = smoothstep(0.99955, 0.99985, sd);
                float glow = pow(sd, 220.0) * 1.1 + pow(sd, 18.0) * 0.3;
                float3 sun = _SunColor.rgb * (disc * 9.0 + glow);

                // Clouds on a plane overhead, dissolving into the haze towards the horizon.
                if (up > 0.0)
                {
                    float2 uv = d.xz / (up + 0.18) * _CloudScale + _Time.y * _CloudSpeed * float2(1.0, 0.35);
                    float density = fbm(uv);
                    float threshold = lerp(0.74, 0.34, _Coverage);
                    float cover = smoothstep(threshold, threshold + 0.17, density);
                    float towards = fbm(uv + flatSun * 0.22);
                    float light = saturate(0.55 + (density - towards) * 2.4);
                    float3 cloud = lerp(_CloudShade.rgb, _CloudLit.rgb, light);
                    cloud = lerp(cloud, _SunTint.rgb * 1.15, pow(sd, 5.0) * 0.45);
                    float fade = smoothstep(0.02, 0.26, up);
                    sun *= 1.0 - cover * 0.85;
                    sky = lerp(sky, cloud, cover * fade * 0.94);
                }

                sky += sun;

                // Below the horizon the sky closes into the horizon colour (the fog colour of the world).
                sky = lerp(sky, _Horizon.rgb * 0.92, smoothstep(0.0, -0.12, up));
                return half4(sky * _Exposure, 1.0);
            }
            ENDHLSL
        }
    }
}
