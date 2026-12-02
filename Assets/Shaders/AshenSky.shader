// The dusk sky as an ink illustration (art-style «Свет»): a gradient from the warm horizon through plum to the dark top,
// dark bands of cloud (lit amber at their edges near the moon) and a huge amber moon with mottled seas, a darker limb
// and a wide warm glow round it. The horizon sits a little below eye level (_Dip), where the valley floor is.
// The clouds are 3D noise on the view direction stretched upward, so they lie in bands of constant height from every side
// with no seam. Atmosphere sets _MoonDir and _MoonRadius.
Shader "AshenGambit/Sky"
{
    Properties
    {
        _Top ("Sky Top", Color) = (0.180, 0.122, 0.180, 1)
        _Middle ("Sky Middle", Color) = (0.431, 0.271, 0.322, 1)
        _Horizon ("Sky at the Horizon", Color) = (0.659, 0.392, 0.353, 1)
        _Below ("Below the Horizon", Color) = (0.353, 0.243, 0.290, 1)
        _Cloud ("Cloud", Color) = (0.243, 0.165, 0.227, 1)
        _CloudLit ("Cloud by the Moon", Color) = (0.788, 0.478, 0.271, 1)
        _Moon ("Moon", Color) = (0.949, 0.62, 0.33, 1)
        _MoonShade ("Moon Seas", Color) = (0.788, 0.478, 0.271, 1)
        _MoonBright ("Moon Brightness", Float) = 1.05
        _Dip ("Horizon Dip", Float) = 0.17
        _Glow ("Glow", Color) = (0.788, 0.478, 0.271, 1)
        _GlowWidth ("Glow Width (deg)", Float) = 11
        _MoonDir ("Moon Direction", Vector) = (-0.339, 0.139, 0.930, 0)
        _MoonRadius ("Moon Radius (deg)", Float) = 5
        _CloudDrift ("Cloud Drift", Float) = 0.004
    }

    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" "RenderPipeline" = "UniversalPipeline" }
        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "AshenShared.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Top, _Middle, _Horizon, _Below, _Cloud, _CloudLit, _Moon, _MoonShade, _Glow;
                half _MoonBright, _GlowWidth, _MoonRadius, _CloudDrift, _Dip;
                float4 _MoonDir;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.dir = input.positionOS.xyz;
                return o;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 d = normalize(input.dir);
                float e = d.y + _Dip; // height over the horizon the land shows: the courtyard stands high above the valley, so it lies ~10 degrees low

                half3 sky = lerp(_Horizon.rgb, _Middle.rgb, smoothstep(0.07, 0.17, e)); // warm low down, plum by ~10 degrees up (eye level)
                sky = lerp(sky, _Top.rgb, smoothstep(0.22, 0.8, e));
                sky = lerp(sky, _Below.rgb, smoothstep(0.0, -0.12, e));

                float3 m = normalize(_MoonDir.xyz);
                float ang = degrees(acos(clamp(dot(d, m), -1.0, 1.0)));
                half glow = exp(-max(ang - _MoonRadius, 0.0) / _GlowWidth);
                sky = lerp(sky, _Glow.rgb, glow * 0.55);

                // The disc: seas of noise in its own plane, a darker limb, a crisp edge.
                float3 right = normalize(cross(float3(0, 1, 0), m)), up = cross(m, right);
                float2 uv = float2(dot(d, right), dot(d, up)) / tan(radians(_MoonRadius));
                float aa = max(fwidth(ang), 1e-3);
                half disc = (1.0 - smoothstep(_MoonRadius - aa, _MoonRadius + aa, ang)) * step(0.0, dot(d, m));
                half seas = smoothstep(0.52, 0.58, AshenNoise(float3(uv * 2.4, 3.7)) * 0.7 + AshenNoise(float3(uv * 6.0, 1.3)) * 0.3);
                half3 moon = lerp(_Moon.rgb, _MoonShade.rgb, seas * 0.6) * lerp(1.0, 0.8, pow(saturate(dot(uv, uv)), 3.0)) * _MoonBright;
                half3 color = lerp(sky, moon, disc);

                // Clouds: dark bands about 3 degrees apart from 2 degrees up, fewer higher up: streaky noise nudged toward the bands,
                // which waver and break along the azimuth; their fringes and bodies take the moon's glow near it. Drawn over the
                // moon at half strength.
                float t = _Time.y * _CloudDrift;
                float3 q = float3(d.x * 1.7 + t, d.y * 30.0, d.z * 1.7 - t * 0.6);
                float n = AshenNoise(q) * 0.6 + AshenNoise(q * float3(2.3, 2.1, 2.3) + 5.1) * 0.28 + AshenNoise(q * 4.7 + 9.3) * 0.12;
                float lane = AshenNoise(float3(d.x * 0.9 + 3.1, 0.0, d.z * 0.9 - 1.7));
                float c = n + 0.16 * sin(e * 120.0 + (lane - 0.5) * 5.0) - 0.08 * smoothstep(0.15, 0.4, e);
                half band = smoothstep(0.03, 0.05, e) * (1.0 - smoothstep(0.35, 0.6, e));
                float fw = max(fwidth(c), 1e-3);
                half cloud = smoothstep(0.6 - fw, 0.6 + fw, c) * band;
                half fringe = (smoothstep(0.56 - fw, 0.56 + fw, c) * band - cloud) * saturate(glow * 1.6);
                half3 cloudColor = lerp(_Cloud.rgb, _CloudLit.rgb, saturate(glow * 1.4));
                color = lerp(color, _CloudLit.rgb, fringe * (1.0 - disc));
                color = lerp(color, cloudColor, cloud * (1.0 - disc * 0.5));
                return half4(color, 1);
            }
            ENDHLSL
        }
    }
}
