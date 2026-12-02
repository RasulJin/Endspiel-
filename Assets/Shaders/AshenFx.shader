// Unlit effects in the ink look, one shader for Atmosphere's air and fire (materials made at runtime):
// - Dot (particles: ash, sparks, dust, ground-fog puffs): a round spot, crisp to soft (_Softness), tinted by the particle;
// - Flame: an upright card turned to the camera round its own axis, drawn as four swaying tongues on one foot, ragged
//   at the tips, in three flat bands (pale core, #FFB25A, #FF7A2A edge), never the same twice (noise in time, phase from where it stands);
// - Shaft: a moonbeam cone, bright through its middle and fading to its sides and both ends, and out altogether when
//   the camera looks down on it from high up.
// Everything fades where it meets the scene (soft particles, from the depth texture) and takes the fog: alpha-blended
// effects fade to the fog colour, additive ones (_Additive) to nothing.
Shader "AshenGambit/Fx"
{
    Properties
    {
        _Color ("Colour", Color) = (1, 1, 1, 1)
        _Intensity ("Intensity", Float) = 1
        [Enum(Dot, 0, Flame, 1, Shaft, 2)] _Shape ("Shape", Float) = 0
        _Softness ("Dot Softness", Range(0.02, 1)) = 1
        _SoftDistance ("Soft Edge Depth (m)", Float) = 0.3
        _Core ("Flame Core", Color) = (1, 0.86, 0.5, 1)
        _Mid ("Flame", Color) = (1, 0.698, 0.353, 1)
        _Edge ("Flame Edge", Color) = (1, 0.478, 0.165, 1)
        [Toggle] _Additive ("Additive", Float) = 0
        [HideInInspector] _SrcBlend ("Source Blend", Float) = 5
        [HideInInspector] _DstBlend ("Destination Blend", Float) = 10
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "Fx"
            Tags { "LightMode" = "UniversalForward" }
            Blend [_SrcBlend] [_DstBlend]
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "AshenShared.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color, _Core, _Mid, _Edge;
                half _Intensity, _Shape, _Softness, _SoftDistance, _Additive, _SrcBlend, _DstBlend;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : TEXCOORD1;
                float3 positionWS : TEXCOORD2;
                half3 normalWS : TEXCOORD3;
                half fogFactor : TEXCOORD4;
                float seed : TEXCOORD5;
            };

            Varyings Vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                if (_Shape > 0.5 && _Shape < 1.5)
                {
                    float3 centre = TransformObjectToWorld(float3(0, 0, 0));
                    float3 toCamera = _WorldSpaceCameraPos - centre;
                    float3 right = normalize(cross(float3(0, 1, 0), float3(toCamera.x, 0, toCamera.z) + 1e-4));
                    float sx = length(unity_ObjectToWorld._m00_m10_m20), sy = length(unity_ObjectToWorld._m01_m11_m21);
                    positionWS = centre + right * input.positionOS.x * sx + float3(0, 1, 0) * input.positionOS.y * sy;
                    o.seed = frac(centre.x * 0.371 + centre.z * 0.713) * 37.0;
                }
                o.positionWS = positionWS;
                o.positionCS = TransformWorldToHClip(positionWS);
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.uv = input.uv;
                o.color = _Shape < 0.5 ? input.color : half4(1, 1, 1, 1); // particles carry their colour; the meshes have none
                o.fogFactor = AshenFogFactor(o.positionCS.z);
                return o;
            }

            half4 Dot(float2 uv)
            {
                half r = length(uv * 2.0 - 1.0);
                return half4(1, 1, 1, smoothstep(0.0, _Softness, 1.0 - r));
            }

            half4 Flame(float2 uv, float seed)
            {
                float t = _Time.y;
                float x = uv.x * 2.0 - 1.0, y = uv.y;
                float f = -1.0;
                for (int k = 0; k < 4; k++) // four tongues on one wide foot, the inner two tallest, each swaying on its own
                {
                    float side = k - 1.5;                                                      // -1.5 -0.5 0.5 1.5
                    float h = (abs(side) < 1.0 ? 0.88 : 0.6) + 0.14 * AshenNoise(float3(t * 1.4, seed + k * 7.1, 0.0));
                    float yy = y / h;
                    float xx = x - side * 0.3 * (1.0 - yy * 0.6) + (AshenNoise(float3(yy * 2.0 - t * 1.8, seed + k * 3.3, 1.5)) - 0.5) * 0.6 * yy;
                    float w = (abs(side) < 1.0 ? 0.42 : 0.34) * pow(saturate(1.0 - yy), 0.6) * smoothstep(-0.2, 0.18, yy);
                    f = max(f, 1.0 - abs(xx) / max(w, 1e-3));
                }
                float n = AshenNoise(float3(uv.x * 3.5, y * 2.6 - t * 3.0, seed)) * 0.7
                        + AshenNoise(float3(uv.x * 7.0, y * 5.0 - t * 5.0, seed + 3.0)) * 0.3;
                f -= n * (0.2 + 0.6 * y) * 0.8;                                  // licking, ragged toward the tips
                float aa = min(fwidth(f), 0.05) + 1e-3;
                half3 c = lerp(_Edge.rgb, _Mid.rgb, smoothstep(0.3 - aa, 0.3 + aa, f));
                float hot = 0.7 + 0.5 * y;                                       // the pale core keeps low, by the coals
                c = lerp(c, _Core.rgb, smoothstep(hot - aa, hot + aa, f));
                return half4(c, smoothstep(0.03 - aa, 0.03 + aa, f));
            }

            half4 Shaft(Varyings input)
            {
                half3 v = normalize(_WorldSpaceCameraPos - input.positionWS);
                half middle = pow(abs(dot(normalize(input.normalWS), v)), 3.0);                     // soft sides
                half along = smoothstep(0.0, 0.3, input.uv.y) * (1.0 - smoothstep(0.65, 0.95, input.uv.y)); // soft at the floor and the breach
                half low = 1.0 - smoothstep(0.3, 0.5, v.y);                                        // gone when seen from high up
                return half4(1, 1, 1, middle * along * low);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half4 c = _Shape < 0.5 ? Dot(input.uv) : (_Shape < 1.5 ? Flame(input.uv, input.seed) : Shaft(input));
                c *= input.color;
                c.rgb *= _Color.rgb * _Intensity;
                c.a *= _Color.a;

                float2 screenUV = GetNormalizedScreenSpaceUV(input.positionCS);
                float scene = LinearEyeDepth(SampleSceneDepth(screenUV), _ZBufferParams);
                float self = LinearEyeDepth(input.positionCS.z, _ZBufferParams);
                c.a *= saturate((scene - self) / max(_SoftDistance, 1e-3));

                c.rgb = _Additive > 0.5 ? MixFogColor(c.rgb, half3(0, 0, 0), input.fogFactor) : MixFog(c.rgb, input.fogFactor);
                return c;
            }
            ENDHLSL
        }
    }
}
