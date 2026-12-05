// Ashen Gambit's lit shader: an ink illustration. Flat vertex-colour fills (palette x wash baked in Blender) lit in three
// hard steps (lit 1 / shade 0.55 / deep shade 0.3) with the plum shade colour washed into the two shade steps, the moon's
// colour mixed in only a little so the palette stays true, diagonal ink hatching in the shade (twice as dense in deep
// shade), triplanar stone grain, an optional banded rim, an inverted-hull ink outline and a burning dissolve. ShadowCaster, DepthOnly and DepthNormals passes keep shadows, SSAO and the depth texture working.
Shader "AshenGambit/AshenLit"
{
    Properties
    {
        [MainTexture] _BaseMap ("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor ("Base Colour", Color) = (1, 1, 1, 1)
        [Toggle(_VERTEX_COLOR)] _VertexColor ("Multiply by Vertex Colour", Float) = 0

        _ShadeColor ("Shade Colour", Color) = (0.290, 0.208, 0.314, 1)
        _BandSoftness ("Band Softness", Range(0.001, 0.2)) = 0.015
        _LightTint ("Light Colour Mix", Range(0, 1)) = 0.3
        _DeepLevel ("Deep Shade Brightness", Range(0, 1)) = 0.3
        _ShadeWash ("Shade Colour Wash in Deep Shade", Range(0, 1)) = 0.55
        _HatchScale ("Hatch Lines per Metre", Float) = 12
        _HatchStrength ("Hatch Strength", Range(0, 1)) = 0.35
        _OutlineWidth ("Outline Width (m)", Float) = 0.012
        _OutlineColor ("Ink Colour", Color) = (0.102, 0.063, 0.082, 1)

        _GrainScale ("Grain Scale", Float) = 6
        _GrainStrength ("Grain Strength", Range(0, 0.5)) = 0.04

        [HDR] _RimColor ("Rim Colour", Color) = (0, 0, 0, 1)
        _RimPower ("Rim Power", Range(0.5, 8)) = 4

        _LightReach ("Fire Light Reach", Float) = 6
        _FireBands ("Fire Light Bands (2 or 1)", Float) = 2
        _FireGain ("Fire Light Strength", Float) = 1
        _RedBalance ("Balance on Pure Reds", Color) = (1, 1, 1, 1)

        _Dissolve ("Dissolve", Range(0, 1)) = 0
        _EdgeWidth ("Dissolve Edge Width", Range(0, 0.3)) = 0.06
        [HDR] _EdgeColor ("Dissolve Edge Colour", Color) = (4, 1.664, 0.408, 1)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half4 _ShadeColor;
            half _BandSoftness;
            half _LightTint;
            half _DeepLevel;
            half _ShadeWash;
            float _HatchScale;
            half _HatchStrength;
            float _OutlineWidth;
            half4 _OutlineColor;
            float _GrainScale;
            half _GrainStrength;
            half4 _RimColor;
            half _RimPower;
            half _LightReach;
            half _FireBands;
            half _FireGain;
            half4 _RedBalance;
            half _Dissolve;
            half _EdgeWidth;
            half4 _EdgeColor;
        CBUFFER_END

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);

        float Hash(float3 p)
        {
            p = frac(p * 0.3183099 + 0.1);
            p *= 17.0;
            return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
        }

        float Noise(float3 x) // value noise, 0..1
        {
            float3 i = floor(x), f = frac(x);
            f = f * f * (3.0 - 2.0 * f);
            return lerp(lerp(lerp(Hash(i), Hash(i + float3(1, 0, 0)), f.x), lerp(Hash(i + float3(0, 1, 0)), Hash(i + float3(1, 1, 0)), f.x), f.y),
                        lerp(lerp(Hash(i + float3(0, 0, 1)), Hash(i + float3(1, 0, 1)), f.x), lerp(Hash(i + float3(0, 1, 1)), Hash(i + float3(1, 1, 1)), f.x), f.y), f.z);
        }

        // 0..1 over the object; burns where it is below _Dissolve. Object space, so a piece burns the same wherever it stands.
        float DissolveNoise(float3 positionOS)
        {
            return saturate(Noise(positionOS * 4.0) * 0.65 + Noise(positionOS * 11.0) * 0.35);
        }

        void DissolveClip(float3 positionOS)
        {
            clip(DissolveNoise(positionOS) - _Dissolve * 1.001);
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag

            #pragma shader_feature_local _VERTEX_COLOR
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "AshenShared.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3 normalWS : TEXCOORD2;
                float3 positionOS : TEXCOORD3;
                half4 color : TEXCOORD4;
                half fogFactor : TEXCOORD5;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);
                VertexPositionInputs p = GetVertexPositionInputs(input.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.positionOS = input.positionOS.xyz;
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                o.color = input.color;
                o.fogFactor = AshenFogFactor(p.positionCS.z);
                return o;
            }

            // Three light bands: 0 deep shade, 0.5 shade, 1 lit.
            half Band(half x)
            {
                half s = _BandSoftness;
                return 0.5h * smoothstep(0.06h - s, 0.06h + s, x) + 0.5h * smoothstep(0.42h - s, 0.42h + s, x);
            }

            // A value for each band: deep at b = 0, mid at 0.5, lit at 1.
            half PerBand(half b, half deep, half mid, half lit)
            {
                return b < 0.5h ? lerp(deep, mid, b * 2.0h) : lerp(mid, lit, b * 2.0h - 1.0h);
            }

            float3 Triplanar(half3 n)
            {
                float3 w = abs(n);
                return w / (w.x + w.y + w.z);
            }

            // Ink lines, 1/_HatchScale m apart.
            half Lines(float u)
            {
                float t = abs(frac(u) - 0.5) * 2.0;          // 0 on a line, 1 between lines
                float fw = fwidth(u) * 2.0;
                half ink = 1.0 - smoothstep(0.28 - fw, 0.28 + fw, 1.0 - t);
                return lerp(ink, 0.28h, saturate(fw * 1.5 - 0.5));   // too dense to draw: fade to the lines' average ink
            }

            // One set of lines at 45 degrees in the face's own plane (along its level direction and up it), so a face turned
            // between two axes never gets two crossing sets.
            half Hatch(float3 pos, half3 n, float density)
            {
                float3 t = cross(float3(0, 1, 0), n);
                t = dot(t, t) > 1e-4 ? normalize(t) : float3(1, 0, 0);
                return Lines((dot(pos, t) + dot(pos, cross(n, t))) * _HatchScale * density * 0.70710678);
            }

            half Grain(float3 pos, float3 w)
            {
                float3 q = pos * _GrainScale;
                return Noise(float3(q.zy, 0)) * w.x + Noise(float3(q.xz, 7)) * w.y + Noise(float3(q.xy, 13)) * w.z;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                float edge = DissolveNoise(input.positionOS) - _Dissolve * 1.001;
                clip(edge);

                half3 n = normalize(input.normalWS);
                half3 v = GetWorldSpaceNormalizeViewDir(input.positionWS);
                float3 w = Triplanar(n);

                half3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb * _BaseColor.rgb;
                #if defined(_VERTEX_COLOR)
                    half3 vc = input.color.rgb;   // the FBX carries sRGB vertex colours
                    #if !defined(UNITY_COLORSPACE_GAMMA)
                        vc = SRGBToLinear(vc);
                    #endif
                    albedo *= vc;
                #endif
                albedo *= 1.0h + (Grain(input.positionWS, w) - 0.5h) * 2.0h * _GrainStrength;
                // Pure reds only (the banner cloth, not its pole or sigil): a little green and blue kept so the grade's ACES and
                // saturation don't burn them into a flat pure red. White by default.
                half red = smoothstep(0.6h, 0.8h, (albedo.r - max(albedo.g, albedo.b)) / max(albedo.r, 1e-3h));
                albedo *= lerp(half3(1, 1, 1), _RedBalance.rgb, red);

                InputData inputData = (InputData)0;   // the cluster light loop reads these two
                inputData.positionWS = input.positionWS;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);

                // The moon sets the band; a cast shadow drops a lit face to shade, not to deep shade. Its colour only warms
                // the lit step by _LightTint, so a lit tile keeps its palette colour.
                Light mainLight = GetMainLight(TransformWorldToShadowCoord(input.positionWS), input.positionWS, half4(1, 1, 1, 1));
                half moon = max(mainLight.color.r, max(mainLight.color.g, mainLight.color.b));
                half ndl = saturate(dot(n, mainLight.direction)) * mainLight.distanceAttenuation * moon;
                half b = Band(ndl * lerp(0.4h, 1.0h, mainLight.shadowAttenuation));
                half facing = Band(ndl);                                   // for the hatching: the face's turn to the moon
                half reached = Band(ndl * mainLight.shadowAttenuation);    // and the light that reaches it
                half3 hue = lerp(1.0h, mainLight.color / max(moon, 1e-3h), _LightTint);
                half3 color = albedo * PerBand(b, _DeepLevel, lerp(_DeepLevel, 1.0h, 0.36h), 1.0h) * lerp(1.0h, hue, b);
                half bands = b;

                #if defined(_ADDITIONAL_LIGHTS)
                    uint count = GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(count)   // braziers; extra directional lights are not used in this game. _LightReach stretches the
                                              // 1/d^2 falloff so a fire's banded pool spans 5-6 m, not 4. With _FireBands 1 a
                                              // fire gives one even band wherever it reaches (the banners: no split)
                        Light l = GetAdditionalLight(lightIndex, input.positionWS, half4(1, 1, 1, 1));
                        half reach = saturate(dot(n, l.direction)) * l.shadowAttenuation * saturate(l.distanceAttenuation * _LightReach);
                        half bl = _FireBands > 1.5h ? Band(reach) : 0.5h * smoothstep(0.06h - _BandSoftness, 0.06h + _BandSoftness, reach);
                        color += albedo * l.color * bl * 0.5h * _FireGain;
                        bands = max(bands, bl);
                        facing = max(facing, bl);
                        reached = max(reached, bl);
                    LIGHT_LOOP_END
                #endif

                // Shade: the plum sky fills it and the shade colour washes over it, more in deep shade; no grey, no black.
                half3 ambient = SampleSH(n);
                #if defined(_SCREEN_SPACE_OCCLUSION)
                    ambient *= GetScreenSpaceAmbientOcclusion(inputData.normalizedScreenSpaceUV).indirectAmbientOcclusion;
                #endif
                color += albedo * ambient * (1.0h - bands);
                color = lerp(color, _ShadeColor.rgb, PerBand(bands, _ShadeWash, _ShadeWash * 0.55h, 0.0h));

                half rim = pow(1.0h - saturate(dot(n, v)), _RimPower);
                color += _RimColor.rgb * smoothstep(0.3h - _BandSoftness, 0.3h + _BandSoftness, rim);

                // Hatching follows the light bands, never the albedo: none on faces turned to the moon (lit tops stay clean even
                // under a cast shadow, which only takes the shade colour), single 45 degree lines on faces turned from it, twice
                // as many where, turned away, no light reaches them at all (N.L x shadow in the deep band). Faces looking up
                // (treads, tile and rail tops and their chamfers) are never hatched: the ink goes on walls.
                half inShade = saturate((1.0h - facing) * 2.0h) * (1.0h - smoothstep(0.55h, 0.65h, n.y));
                half inDeep = saturate((0.5h - reached) * 2.0h) * inShade;
                half hatch = max(Hatch(input.positionWS, n, 1.0) * inShade, Hatch(input.positionWS, n, 2.0) * inDeep);
                #if defined(_VERTEX_COLOR)
                    hatch *= input.color.a;   // 0 on faces too narrow to carry lines (set by board.py's paint)
                #endif
                color = lerp(color, _OutlineColor.rgb, hatch * _HatchStrength);

                color += _EdgeColor.rgb * (1.0h - smoothstep(0.0h, max(_EdgeWidth, 1e-4h), edge)) * step(1e-4h, _Dissolve);
                color = MixFog(color, input.fogFactor);
                return half4(color, 1);
            }
            ENDHLSL
        }

        // Ink outline: the back faces pushed out along smoothed normals (UV3, written by ModelImport; the normal otherwise).
        Pass
        {
            Name "Outline"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Front

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "AshenShared.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float3 smoothNormalOS : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionOS : TEXCOORD0;
                half fogFactor : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);
                float3 nOS = dot(input.smoothNormalOS, input.smoothNormalOS) > 0.01 ? input.smoothNormalOS : input.normalOS;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz) + normalize(TransformObjectToWorldNormal(nOS)) * _OutlineWidth;
                // Pushed 2 cm away from the camera: where the hull folds over a flat face (the rim of a crack or a chip) it
                // stays behind that face instead of drawing dotted ink across it; silhouettes keep their line.
                float3 positionVS = TransformWorldToView(positionWS);
                positionVS.z -= 0.02;
                o.positionCS = TransformWViewToHClip(positionVS);
                o.positionOS = input.positionOS.xyz;
                o.fogFactor = AshenFogFactor(o.positionCS.z);
                return o;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                DissolveClip(input.positionOS);
                return half4(MixFog(_OutlineColor.rgb, input.fogFactor), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionOS : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDirectionWS = normalize(_LightPosition - positionWS);
                #else
                    float3 lightDirectionWS = _LightDirection;
                #endif
                o.positionCS = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS)));
                o.positionOS = input.positionOS.xyz;
                return o;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                DissolveClip(input.positionOS);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionOS : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.positionOS = input.positionOS.xyz;
                return o;
            }

            half Frag(Varyings input) : SV_Target
            {
                DissolveClip(input.positionOS);
                return input.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float3 positionOS : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.positionOS = input.positionOS.xyz;
                return o;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                DissolveClip(input.positionOS);
                float3 normalWS = normalize(input.normalWS);
                #if defined(_GBUFFER_NORMALS_OCT)
                    float2 oct = saturate(PackNormalOctQuadEncode(normalWS) * 0.5 + 0.5);
                    return half4(PackFloat2To888(oct), 0.0);
                #else
                    return half4(normalWS, 0.0);
                #endif
            }
            ENDHLSL
        }
    }
}
