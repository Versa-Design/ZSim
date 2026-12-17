// The rider's clothes and skin: one material shared by every rider for the body, the head, the socks
// and the shoes; each rider's look comes in a MaterialPropertyBlock (RiderKit.cs). Each vertex says which part it is
// (uv1.x: 0 skin, 1 torso, 2 seat, 3 thigh, 4 calf, 5 arm, 6 hand, 7 sock, 8 shoe, 9 head, 10 glasses frame, 11 lens;
// the head has the point on the head in uv0 and in its colour r a piece of hair, g the cap, b occlusion) and
// where along it lies (uv1.y: the
// thigh and calf from hip or knee 0 to knee or ankle 1, the arm from the shoulder 0 to the wrist 1, the hand across, the
// shoe's sole 1); uv0 is the point's place round its part (sin and cos of the angle round the part's axis in x and z,
// the height in the part's unit space in y). The jersey's ten patterns are drawn here in the kit's colours, edges
// anti-aliased with screen derivatives; a printed kit (_KitCut.z 1) draws its kit sheet (_KitPrint, made by
// tools/kit-sheet.py: the print over white and its coverage) over the main colour instead. Lighting as ZSim/Rider/Paint. Hand-written, multi_compile only, so it
// ships from the Resources folder and the material is made at run time.
Shader "ZSim/Rider/Kit"
{
    Properties
    {
        _KitMain ("Jersey main", Color) = (0.78, 0.06, 0.18, 1)
        _KitSecond ("Jersey pattern", Color) = (0.04, 0.04, 0.05, 1)
        _KitTrim ("Jersey trim", Color) = (1, 1, 1, 1)
        _Bib ("Bib", Color) = (0.07, 0.07, 0.08, 1)
        _Sock ("Sock", Color) = (0.95, 0.95, 0.96, 1)
        _SockStripe ("Sock stripe", Color) = (0.95, 0.95, 0.96, 1)
        _Shoe ("Shoe", Color) = (0.95, 0.95, 0.96, 1)
        _Glove ("Glove", Color) = (0.07, 0.07, 0.08, 1)
        _Skin ("Skin", Color) = (0.78, 0.58, 0.43, 1)
        _KitShape ("Pattern, sleeve end, sock top, gloves", Vector) = (0, 0.22, 0.6, 1)
        _KitCut ("Gilet, cloth smoothness, printed", Vector) = (0, 0.3, 0, 0)
        _Hair ("Hair", Color) = (0.23, 0.14, 0.09, 1)
        _HairShape ("Hair density, female, bald", Vector) = (1, 0, 0, 0)
        _Cap ("Cap", Color) = (0.78, 0.06, 0.18, 1)
        _GlassesFrame ("Glasses frame", Color) = (0.07, 0.07, 0.08, 1)
        _GlassesLens ("Glasses lens, mirror in alpha", Color) = (0.1, 0.11, 0.13, 0)
        _Face ("Facial hair, brow weight, lips, female", Vector) = (0, 1, 0, 0)
        _Wrap ("Light wrap", Range(0, 1)) = 0.25
        _KitLetters ("ZYCLE across the back", Float) = 0
        _BackMark ("Brand lettering (BrandZycleOnDark)", 2D) = "black" {}
        _KitPrint ("Printed kit sheet (torso wrap, sleeves)", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
        half4 _KitMain;
        half4 _KitSecond;
        half4 _KitTrim;
        half4 _Bib;
        half4 _Sock;
        half4 _SockStripe;
        half4 _Shoe;
        half4 _Glove;
        half4 _Skin;
        float4 _KitShape;
        float4 _KitCut;
        half4 _Hair;
        float4 _HairShape;
        half4 _Cap;
        half4 _GlassesFrame;
        half4 _GlassesLens;
        float4 _Face;
        half _Wrap;
        half _KitLetters;
        CBUFFER_END
        TEXTURE2D(_BackMark);
        SAMPLER(sampler_BackMark);
        TEXTURE2D(_KitPrint);
        SAMPLER(sampler_KitPrint);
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
                float3 place : TEXCOORD0;
                float2 part : TEXCOORD1;
                half4 colour : COLOR;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float3 place : TEXCOORD2;
                float2 part : TEXCOORD3;
                half fogFactor : TEXCOORD4;
                half4 colour : TEXCOORD5;
                // The side of the body (object x): which sleeve of a printed kit's sheet.
                float side : TEXCOORD6;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.place = v.place;
                o.part = v.part;
                o.colour = v.colour;
                o.side = v.positionOS.x;
                o.positionHCS = TransformWorldToHClip(o.positionWS);
                o.fogFactor = ComputeFogFactor(o.positionHCS.z);
                return o;
            }

            // 0 below the edge, 1 above, over about a pixel.
            float Step(float edge, float value)
            {
                float w = max(fwidth(value) * 0.75, 1e-4);
                return smoothstep(edge - w, edge + w, value);
            }

            // 1 within half a width of the centre.
            float Band(float value, float centre, float halfWidth)
            {
                return 1.0 - Step(halfWidth, abs(value - centre));
            }

            // One hoop of the hoops pattern: n counts the hoops up from the waist (0 the one across the lower back).
            float Hoop(float y, float n)
            {
                float t = (y + 0.1) * 2.2;
                float f = t - n;
                return (floor(t) == n ? 1.0 : 0.0) * Step(0.55, f) * (1.0 - Step(0.85, f));
            }

            // The printed kit's torso: one wrap of the sheet's upper 768 rows round the body, the chest's middle at
            // u 0.25 and the back's at 0.75; the collar (y 1.10) at the top row, the hem (y -0.85) at row 767. atan2 jumps at
            // the back's middle, so the texture's derivatives come from whichever of two cuts is smooth here.
            half4 PrintTorso(float3 p)
            {
                float u = 0.25 - atan2(p.x, p.z) * (0.5 / PI);
                float uWrapped = frac(u);
                float uOther = frac(u + 0.5) - 0.5;
                float row = clamp((1.1 - p.y) / 1.95 * 768.0, 0.5, 767.5);
                float v = 1.0 - (row / 1024.0);
                float2 dx = float2(abs(ddx(uWrapped)) < abs(ddx(uOther)) ? ddx(uWrapped) : ddx(uOther), ddx(v));
                float2 dy = float2(abs(ddy(uWrapped)) < abs(ddy(uOther)) ? ddy(uWrapped) : ddy(uOther), ddy(v));
                return SAMPLE_TEXTURE2D_GRAD(_KitPrint, sampler_KitPrint, float2(uWrapped, v), dx, dy);
            }

            // A patterned jersey on the torso: p = (sin, height, cos) round the torso's axis, +cos the chest.
            half3 PatternJersey(float3 p)
            {
                float s = p.x;
                float y = p.y;
                float c = p.z;
                float pattern = _KitShape.x;
                float second = 0.0;
                float trim = 0.0;
                // On the back, bands that crossed the ZYCLE letters (BackLetters' zone: y 0.16-0.54 within 0.78
                // rad of the spine) move out of it; back is 0 on the front and at the sides, 1 behind the letters.
                float back = smoothstep(0.0, 0.68, -c);
                if (pattern < 0.5)
                {
                    // Plain.
                }
                else if (pattern < 1.5)
                {
                    // Hoops across chest and back; on the back the lowest one drops under the letters.
                    float hoops = Hoop(y, -1.0) + Hoop(y, 1.0) + Hoop(y + (0.2 * back), 0.0);
                    second = saturate(hoops) * Step(-0.55, y) * (1.0 - Step(0.8, y));
                }
                else if (pattern < 2.5)
                {
                    // A sash from the right shoulder to the left hip, round the back too; on the back it runs low, under the
                    // letters, to the hip.
                    float frontSash = s * 0.85 - (y - 0.15) * 0.8;
                    float backSash = 0.8 * (-0.44 + (0.46 * s) - y);
                    second = Band(lerp(frontSash, backSash, back), 0.0, 0.2);
                }
                else if (pattern < 3.5)
                {
                    // Two chevrons pointing down the chest; on the back they sit under the letters.
                    float d = y + abs(s) * 0.5 + (0.42 * back);
                    second = max(Band(d, 0.45, 0.1), Band(d, 0.12, 0.06));
                }
                else if (pattern < 4.5)
                {
                    // Side panels under the arms.
                    second = Step(0.7, abs(s));
                }
                else if (pattern < 5.5)
                {
                    // A fade from the main colour at the waist to the second at the shoulders.
                    second = smoothstep(-0.6, 0.95, y);
                }
                else if (pattern < 6.5)
                {
                    // Pinstripes round the body.
                    float t = frac(atan2(s, c) * (18.0 / (2.0 * PI)));
                    second = Band(t, 0.5, 0.07);
                }
                else if (pattern < 7.5)
                {
                    // A block over the chest and shoulders, a trim line under it.
                    second = Step(0.3, y);
                    trim = Band(y, 0.3, 0.025);
                }
                else if (pattern < 8.5)
                {
                    // A shoulder yoke, deeper over the shoulders.
                    second = Step(0.66 - abs(s) * 0.1, y);
                }
                else
                {
                    // A collar band and a chest band; on the back the band rises over the letters.
                    second = Step(1.03, y);
                    trim = Band(y, 0.36 + (0.27 * back), 0.06);
                }

                half3 colour = lerp(_KitMain.rgb, _KitSecond.rgb, second);
                // The collar in the trim colour; a gilet's zip down the front.
                trim = max(trim, Step(1.075, y) * (pattern > 8.5 ? 0.0 : 1.0));
                trim = max(trim, _KitCut.x * Band(s, 0.0, 0.025) * Step(0.0, c));
                return lerp(colour, _KitTrim.rgb, trim);
            }

            // The jersey on the torso: its pattern, or its print with the collar in the trim colour.
            half3 Jersey(float3 p)
            {
                if (_KitCut.z > 0.5)
                {
                    // The sheet holds the print over white and its coverage: over another main colour, the uncovered part
                    // takes that colour.
                    half4 print = PrintTorso(p);
                    half3 printed = saturate(print.rgb + ((1.0 - print.a) * (_KitMain.rgb - 1.0)));
                    return lerp(printed, _KitTrim.rgb, Step(1.075, p.y));
                }

                return PatternJersey(p);
            }

            // ZYCLE across the upper back, in the torso's own coordinates, so it bends and moves with the jersey
            // (it was a flat text quad hanging behind the back). The letters are the right-hand part of the brand picture.
            // The ink is light or dark against the jersey's colour in the middle of the letters (on display, sRGB,
            // brightness), and a thin outline in the other colour keeps them readable over any band; printed kits have their
            // own lettering and get none.
            #define LETTERS_HALF_ANGLE 0.78
            #define LETTERS_BOTTOM 0.16
            #define LETTERS_TOP 0.54
            half3 BackLetters(float3 p, half3 colour)
            {
                if (_KitLetters < 0.5 || _KitCut.z > 0.5 || p.z > 0.0)
                {
                    return colour;
                }

                float angle = atan2(p.x, -p.z);
                float v = (p.y - LETTERS_BOTTOM) / (LETTERS_TOP - LETTERS_BOTTOM);
                if (abs(angle) > LETTERS_HALF_ANGLE || v < 0.0 || v > 1.0)
                {
                    return colour;
                }

                float u = 0.285 + (0.70 * ((angle / LETTERS_HALF_ANGLE) * 0.5 + 0.5));
                // The brand lettering is thin: the strongest of five samples thickens its strokes so it reads at a distance;
                // the strongest of eight further out is the outline.
                half mask = 0.0;
                const float2 offsets[5] = { float2(0, 0), float2(0.0035, 0), float2(-0.0035, 0), float2(0, 0.022), float2(0, -0.022) };
                for (int k = 0; k < 5; k++)
                {
                    half4 t = SAMPLE_TEXTURE2D(_BackMark, sampler_BackMark, float2(u, v) + offsets[k]);
                    mask = max(mask, t.a * min(t.r, min(t.g, t.b)));
                }

                half halo = 0.0;
                const float2 rim[8] = { float2(0.0095, 0), float2(-0.0095, 0), float2(0, 0.06), float2(0, -0.06),
                    float2(0.0068, 0.042), float2(-0.0068, 0.042), float2(0.0068, -0.042), float2(-0.0068, -0.042) };
                for (int r = 0; r < 8; r++)
                {
                    half4 t = SAMPLE_TEXTURE2D(_BackMark, sampler_BackMark, float2(u, v) + rim[r]);
                    halo = max(halo, t.a * min(t.r, min(t.g, t.b)));
                }

                halo = max(halo, mask);
                half3 behind = PatternJersey(float3(0.0, (LETTERS_BOTTOM + LETTERS_TOP) * 0.5, -1.0));
                half3 display = pow(max(behind, 0.0), 1.0 / 2.2);
                half bright = dot(display, half3(0.299, 0.587, 0.114));
                half3 dark = half3(0.008, 0.008, 0.01);
                half3 light = half3(0.91, 0.89, 0.84);
                half3 ink = bright > 0.5 ? dark : light;
                half3 rimColour = bright > 0.5 ? light : dark;
                return lerp(lerp(colour, rimColour, halo), ink, mask);
            }

            // The printed kit's sleeve: the sheet's lower rows, the left arm in its left half; across, the angle
            // round the arm; down, the shoulder to the cuff.
            half4 PrintSleeve(float3 p, float along, float side)
            {
                float u = 0.5 + atan2(p.x, p.z) * (0.5 / PI);
                float uWrapped = frac(u);
                float uOther = frac(u + 0.5) - 0.5;
                float offsetU = side < 0.0 ? 0.0 : 0.5;
                float row = 768.0 + clamp(along / max(_KitShape.y, 0.05), 0.0, 1.0) * 255.0;
                float v = 1.0 - (clamp(row, 768.5, 1023.5) / 1024.0);
                float2 dx = float2(abs(ddx(uWrapped)) < abs(ddx(uOther)) ? ddx(uWrapped) : ddx(uOther), ddx(v));
                float2 dy = float2(abs(ddy(uWrapped)) < abs(ddy(uOther)) ? ddy(uWrapped) : ddy(uOther), ddy(v));
                return SAMPLE_TEXTURE2D_GRAD(_KitPrint, sampler_KitPrint, float2(offsetU + (uWrapped * 0.5), v), dx * float2(0.5, 1.0), dy * float2(0.5, 1.0));
            }

            half3 Sleeve(float3 p, float along, float side)
            {
                if (_KitCut.z > 0.5)
                {
                    half4 print = PrintSleeve(p, along, side);
                    return saturate(print.rgb + ((1.0 - print.a) * (_KitMain.rgb - 1.0)));
                }

                float pattern = _KitShape.x;
                // Panels, fade, block and yoke carry their second colour down the sleeve; a gilet shows its long-sleeved under-jersey
                // in the second colour.
                bool second = (pattern > 3.5 && pattern < 5.5) || (pattern > 6.5 && pattern < 8.5);
                half3 colour = (_KitCut.x > 0.5 || second) ? _KitSecond.rgb : _KitMain.rgb;
                half3 cuff = _KitTrim.rgb;
                return lerp(colour, cuff, Band(along, _KitShape.y - 0.018, 0.018));
            }

            half3 SockColour(float along)
            {
                float top = _KitShape.z;
                float stripes = max(Band(along, top + 0.05, 0.018), Band(along, top + 0.11, 0.018));
                return lerp(_Sock.rgb, _SockStripe.rgb, stripes);
            }

            // The head. Keep the hairline in step with HeadDetails.Hairline in C#.
            static const float2 HairKnots[9] =
            {
                float2(0.0, 0.072), float2(0.55, 0.068), float2(0.85, 0.05), float2(1.12, 0.036), float2(1.62, 0.036),
                float2(1.88, 0.02), float2(2.15, -0.035), float2(2.6, -0.062), float2(PI, -0.07)
            };

            // |Azimuth| round the skull's vertical axis (its centre 8 mm behind the head's): 0 ahead, pi behind.
            float HeadAzimuth(float3 p)
            {
                return abs(atan2(p.x, p.z + 0.008));
            }

            float HairlineY(float a, float female)
            {
                float y = HairKnots[8].y;
                [unroll]
                for (int i = 8; i >= 1; i--)
                {
                    if (a <= HairKnots[i].x)
                    {
                        float t = saturate((a - HairKnots[i - 1].x) / (HairKnots[i].x - HairKnots[i - 1].x));
                        y = lerp(HairKnots[i - 1].y, HairKnots[i].y, t * t * (3.0 - 2.0 * t));
                    }
                }

                if (female > 0.5)
                {
                    y -= 0.008 * saturate((a - 2.2) / 0.9);
                }
                else
                {
                    float sideburn = saturate(1.0 - abs(a - 1.22) / 0.08);
                    y = lerp(y, -0.008, saturate(sideburn * 3.0));
                }

                return y;
            }

            // Facial hair of a kind (1 stubble, 2 beard, 3 goatee, 4 moustache), the lips kept clear.
            float BeardCover(float3 p, float kind, float lips)
            {
                float ax = abs(p.x);
                float a = HeadAzimuth(p);
                // The upper edge, as HeadDetails.BeardLine: from the sideburn down the cheek to the corners of the mouth.
                float t1 = saturate((a - 0.45) / 0.45);
                float t2 = saturate((a - 0.9) / 0.3);
                float t3 = saturate((a - 1.2) / 0.1);
                float top = a < 0.9 ? lerp(-0.05, -0.034, t1 * t1 * (3.0 - 2.0 * t1))
                    : a < 1.2 ? lerp(-0.034, -0.01, t2 * t2 * (3.0 - 2.0 * t2))
                    : lerp(-0.01, -0.006, t3);
                top += 0.0012 * sin(a * 70.0 + 1.7);
                float beard = (1.0 - smoothstep(top - 0.003, top + 0.001, p.y)) * Step(-0.11, p.y) * (1.0 - Step(1.25, a));
                float moustache = (1.0 - Step(0.0045, abs(p.y + 0.039))) * (1.0 - Step(0.027, ax)) * Step(0.06, p.z);
                // The goatee: a rounded patch on the chin, below the lips.
                float2 gq = float2(ax / (0.009 + 0.009 * saturate((-0.06 - p.y) / 0.025)), (p.y + 0.087) / 0.029);
                float goatee = (1.0 - smoothstep(0.6, 1.0, dot(gq, gq))) * (1.0 - smoothstep(-0.062, -0.057, p.y)) * Step(0.04, p.z) * 0.8;
                float cover = kind > 3.5 ? moustache
                    : kind > 2.5 ? max(moustache, goatee)
                    : max(beard, moustache);
                return cover * (1.0 - lips) * (kind > 0.5 && p.z > -0.03 ? 1.0 : 0.0);
            }

            // Skin, face, hair and cap of the head at a point on it.
            half3 Head(float3 p, half4 tags, out half smoothness)
            {
                float ax = abs(p.x);
                float female = _Face.w;
                half3 skin = _Skin.rgb;
                half3 colour = skin;
                smoothness = 0.35;
                float front = Step(0.05, p.z);

                // Lips and the line between them.
                float lipsFull = _Face.z;
                float2 lq = float2(ax / (0.021 * (1.0 + 0.1 * lipsFull)), (p.y + 0.052) / (0.0085 * (1.0 + 0.3 * lipsFull)));
                float lips = (1.0 - Step(1.0, dot(lq, lq))) * front;
                colour = lerp(colour, skin * half3(0.8, 0.56, 0.54), lips * (0.55 + 0.25 * female));
                float mouth = Band(p.y, -0.052 + 0.002 * (ax / 0.02) * (ax / 0.02), 0.0006) * (1.0 - Step(0.02, ax)) * front;
                colour *= 1.0 - 0.5 * mouth;

                // Eyes: a muted white, the iris and pupil, the upper lid's line and the crease above it.
                float2 e = float2((ax - 0.032) / 0.0115, (p.y - 0.008) / 0.0048);
                float eye = (1.0 - Step(1.0, dot(e, e))) * front;
                float2 iq = float2(ax - 0.032, p.y - 0.0085);
                half3 eyeColour = lerp(skin, half3(0.82, 0.79, 0.74), 0.6);
                eyeColour = lerp(eyeColour, half3(0.2, 0.13, 0.08), 1.0 - Step(0.0042, length(iq)));
                eyeColour = lerp(eyeColour, half3(0.02, 0.02, 0.02), 1.0 - Step(0.0016, length(iq)));
                colour = lerp(colour, eyeColour, eye);
                float lid = Band(length(e), 1.0, 0.16) * Step(0.0078, p.y) * front;
                colour = lerp(colour, half3(0.06, 0.045, 0.04), lid);
                float crease = Band(length(e * float2(1.0, 0.75)), 1.5, 0.35) * Step(0.011, p.y) * front;
                colour *= 1.0 - 0.18 * crease;

                // Brows in the hair's colour, lighter on a female face.
                float browWeight = _Face.y;
                float by = 0.025 + 0.0045 * (1.0 - ((ax - 0.034) / 0.02) * ((ax - 0.034) / 0.02));
                float taper = 1.0 - saturate((ax - 0.04) / 0.016) * 0.6;
                float brow = Band(p.y, by, (0.0016 + 0.0012 * browWeight) * taper) * Step(0.014, ax) * (1.0 - Step(0.055, ax)) * front;
                colour = lerp(colour, _Hair.rgb * 0.85, brow * (0.55 + 0.4 * browWeight));

                // Nostrils.
                float2 nq = float2(ax - 0.0075, p.y + 0.029);
                colour *= 1.0 - 0.6 * (1.0 - Step(0.0028, length(nq))) * Step(0.09, p.z);

                // Facial hair: stubble shows the skin through, a beard does not.
                float kind = round(_Face.x);
                float grain = 0.85 + 0.15 * sin(dot(p, float3(2900.0, 3100.0, 2700.0)));
                float facial = BeardCover(p, kind, lips) * (kind < 1.5 ? 0.42 : 0.9) * grain;
                colour = lerp(colour, _Hair.rgb * 0.9, facial);

                // The hair on the scalp: the hairline drawn here, sharper than the grid; pieces of hair are all hair.
                float a = HeadAzimuth(p);
                float hairY = HairlineY(a, female) + 0.0006 * sin(a * 23.0 + 0.5);
                float hair = smoothstep(hairY - 0.002, hairY + 0.001, p.y);
                hair = max(hair * _HairShape.x, tags.r);
                // Fine strands running back over the head, faded out where they would shimmer.
                float phase = a * 140.0 + 30.0 * sin(p.y * 60.0);
                half strands = 0.93 + 0.07 * sin(phase) * saturate(1.5 - fwidth(phase));
                colour = lerp(colour, _Hair.rgb * strands, hair);
                smoothness = lerp(smoothness, 0.45, hair);

                // The cap, its six panels' seams.
                float cap = Step(0.5, tags.g);
                float seam = Band(frac(atan2(p.x, p.z + 0.008) * (3.0 / PI) + 0.5), 0.5, 0.04) * Step(0.07, p.y);
                half3 capColour = _Cap.rgb * (1.0 - 0.25 * seam);
                colour = lerp(colour, capColour, cap);
                smoothness = lerp(smoothness, 0.25, cap);
                return colour;
            }

            half3 Albedo(float3 place, float2 part, half4 tags, float side, out half smoothness, out half occlusion, out half metal)
            {
                float region = round(part.x);
                float along = part.y;
                half cloth = _KitCut.y;
                half skinSmooth = 0.35;
                smoothness = cloth;
                occlusion = 1.0;
                metal = 0.0;
                if (region > 8.5)
                {
                    occlusion = tags.b;
                    if (region < 9.5)
                    {
                        return Head(place, tags, smoothness);
                    }

                    if (region < 10.5)
                    {
                        smoothness = 0.75;
                        return _GlassesFrame.rgb;
                    }

                    // The lens: glossy and dark, or a bright mirror in its colour.
                    smoothness = 0.95;
                    metal = _GlassesLens.a;
                    return _GlassesLens.rgb;
                }

                if (region < 0.5)
                {
                    smoothness = skinSmooth;
                    return _Skin.rgb;
                }

                if (region < 1.5)
                {
                    // The torso: the bib below the waist.
                    float bib = 1.0 - Step(-0.8, place.y);
                    smoothness = lerp(cloth, 0.3, bib);
                    return lerp(BackLetters(place, Jersey(place)), _Bib.rgb, bib);
                }

                if (region < 2.5)
                {
                    smoothness = 0.3;
                    return _Bib.rgb;
                }

                if (region < 3.5)
                {
                    // The thigh: the shorts to a hand above the knee, a gripper band in the kit's colour.
                    float skin = Step(0.78, along);
                    half3 shorts = lerp(_Bib.rgb, _KitMain.rgb, Band(along, 0.76, 0.02));
                    smoothness = lerp(0.3, skinSmooth, skin);
                    return lerp(shorts, _Skin.rgb, skin);
                }

                if (region < 4.5)
                {
                    float sock = Step(_KitShape.z, along);
                    smoothness = lerp(skinSmooth, 0.2, sock);
                    return lerp(_Skin.rgb, SockColour(along), sock);
                }

                if (region < 5.5)
                {
                    float skin = Step(_KitShape.y, along);
                    smoothness = lerp(cloth, skinSmooth, skin);
                    return lerp(Sleeve(place, along, side), _Skin.rgb, skin);
                }

                if (region < 6.5)
                {
                    // Gloves: none or full.
                    float glove = _KitShape.w < 0.5 ? 0.0 : 1.0;
                    smoothness = lerp(skinSmooth, 0.25, glove);
                    return lerp(_Skin.rgb, _Glove.rgb, glove);
                }

                if (region < 7.5)
                {
                    smoothness = 0.2;
                    return SockColour(along);
                }

                // The shoe: its colour over a dark sole.
                float sole = Step(0.5, along);
                smoothness = lerp(0.55, 0.3, sole);
                return lerp(_Shoe.rgb, half3(0.05, 0.05, 0.055), sole);
            }

            half4 frag(Varyings i) : SV_Target
            {
                half smoothness;
                half baked;
                half metal;
                half3 albedo = Albedo(i.place, i.part, i.colour, i.side, smoothness, baked, metal);
                half3 n = normalize(i.normalWS);
                half3 v = SafeNormalize(_WorldSpaceCameraPos - i.positionWS);
                half roughness = max(0.02, (1.0 - smoothness) * (1.0 - smoothness));

                Light light = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half3 l = light.direction;
                half ndl = dot(n, l);
                half diffuse = saturate((ndl + _Wrap) / (1.0 + _Wrap));
                half3 ambient = max(SampleSH(n), 0.0) * baked;
                half directOcclusion = 1.0;
                #if defined(_SCREEN_SPACE_OCCLUSION)
                AmbientOcclusionFactor occlusion = GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(i.positionHCS));
                ambient *= occlusion.indirectAmbientOcclusion;
                directOcclusion = occlusion.directAmbientOcclusion;
                #endif
                half3 direct = light.color * (light.shadowAttenuation * directOcclusion * lerp(1.0, baked, 0.5));

                half3 h = SafeNormalize(l + v);
                half ndh = saturate(dot(n, h));
                half ldh = saturate(dot(l, h));
                half r2 = roughness * roughness;
                half d = ndh * ndh * (r2 - 1.0) + 1.0;
                half specular = r2 / (PI * d * d + 1e-4) / (max(0.1, ldh * ldh) * (roughness * 4.0 + 2.0));
                half fresnelL = 0.04 + 0.96 * pow(1.0 - ldh, 5.0);
                half3 highlight = direct * (specular * fresnelL * saturate(ndl));

                half ndv = saturate(dot(n, v));
                half fresnelV = (0.04 + 0.96 * pow(1.0 - ndv, 5.0)) * smoothness * smoothness;
                half3 reflected = max(SampleSH(reflect(-v, n)), 0.0) * fresnelV;

                half3 color = albedo * (ambient + direct * diffuse) * (1.0 - fresnelV) + highlight + reflected;
                // A mirror lens reflects the sky and the sun in its own colour.
                color = lerp(color, albedo * (max(SampleSH(reflect(-v, n)), 0.0) * 1.3 + highlight * 4.0) + albedo * 0.15, metal);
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
