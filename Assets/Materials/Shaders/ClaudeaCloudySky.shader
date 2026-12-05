Shader "Skybox/Claudea Cloudy Sky"
{
    Properties
    {
        [Header(Sky Gradient)]
        _SkyTopColor ("Zenith Color", Color) = (0.09, 0.32, 0.72, 1)
        _SkyMidColor ("Mid Sky Color", Color) = (0.20, 0.54, 0.89, 1)
        _HorizonColor ("Horizon Haze Color", Color) = (0.72, 0.87, 0.98, 1)
        _GroundColor ("Lower Haze Color", Color) = (0.46, 0.58, 0.72, 1)

        [Header(Sun)]
        _SunDirection ("Sun Direction", Vector) = (-0.55, 0.58, -0.60, 0)
        _SunColor ("Sun Color", Color) = (1.0, 0.94, 0.82, 1)
        _SunSize ("Sun Disc Size", Range(0.005, 0.15)) = 0.022
        _SunIntensity ("Sun Glow Intensity", Range(0.0, 3.0)) = 0.85

        [Header(Clouds)]
        _CloudLightColor ("Cloud Sunlit Color", Color) = (1.0, 0.99, 0.96, 1)
        _CloudShadowColor ("Cloud Shadow Color", Color) = (0.45, 0.58, 0.78, 1)
        _CloudCoverage ("Cloud Coverage", Range(0.0, 1.0)) = 0.56
        _CloudSoftness ("Cloud Edge Softness", Range(0.02, 0.35)) = 0.095
        _CloudScale ("Cloud Scale", Range(0.5, 8.0)) = 2.85
        _CloudSpeed ("Cloud Drift Speed", Range(0.0, 0.2)) = 0.012

        [Header(Controls)]
        _Rotation ("Rotation", Range(0, 360)) = 0
        _Exposure ("Exposure", Range(0.2, 2.5)) = 1.0
    }

    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            half3 _SkyTopColor;
            half3 _SkyMidColor;
            half3 _HorizonColor;
            half3 _GroundColor;

            float3 _SunDirection;
            half3 _SunColor;
            float _SunSize;
            float _SunIntensity;

            half3 _CloudLightColor;
            half3 _CloudShadowColor;
            float _CloudCoverage;
            float _CloudSoftness;
            float _CloudScale;
            float _CloudSpeed;

            float _Rotation;
            float _Exposure;

            struct appdata
            {
                float4 vertex : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 viewDir : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float3 RotateAroundY(float3 dir, float degrees)
            {
                float rad = radians(degrees);
                float s, c;
                sincos(rad, s, c);
                float2x2 m = float2x2(c, -s, s, c);
                return float3(mul(m, dir.xz), dir.y).xzy;
            }

            float Hash31(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            float Noise3D(float3 p)
            {
                float3 i = floor(p);
                float3 f = frac(p);
                float3 u = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);

                float n000 = Hash31(i + float3(0, 0, 0));
                float n100 = Hash31(i + float3(1, 0, 0));
                float n010 = Hash31(i + float3(0, 1, 0));
                float n110 = Hash31(i + float3(1, 1, 0));
                float n001 = Hash31(i + float3(0, 0, 1));
                float n101 = Hash31(i + float3(1, 0, 1));
                float n011 = Hash31(i + float3(0, 1, 1));
                float n111 = Hash31(i + float3(1, 1, 1));

                float nx00 = lerp(n000, n100, u.x);
                float nx10 = lerp(n010, n110, u.x);
                float nx01 = lerp(n001, n101, u.x);
                float nx11 = lerp(n011, n111, u.x);

                float nxy0 = lerp(nx00, nx10, u.y);
                float nxy1 = lerp(nx01, nx11, u.y);

                return lerp(nxy0, nxy1, u.z);
            }

            float FbmSmooth(float3 p)
            {
                float val = 0.0;
                float amp = 0.54;
                float freq = 1.0;
                float norm = 0.0;
                for (int i = 0; i < 5; i++)
                {
                    val += amp * Noise3D(p * freq);
                    norm += amp;
                    freq *= 2.08;
                    amp *= 0.49;
                    p += float3(17.3, 6.7, 11.9);
                }
                return val / max(norm, 1e-4);
            }

            float CloudDensityAt(float3 domeCoord, float3 windOffset)
            {
                float3 p = domeCoord * _CloudScale + windOffset;
                float warpX = FbmSmooth(p * 0.45) - 0.5;
                float warpZ = FbmSmooth(p * 0.45 + float3(5.2, 1.7, 9.4)) - 0.5;
                float baseNoise = FbmSmooth(p + float3(warpX, 0.0, warpZ) * 0.85);
                float detail = FbmSmooth(p * 2.25 + float3(-3.4, 2.1, 7.8));
                float combined = baseNoise * 0.78 + detail * 0.22;
                float threshold = lerp(0.68, 0.40, _CloudCoverage);
                return smoothstep(threshold - _CloudSoftness, threshold + _CloudSoftness, combined);
            }

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.viewDir = RotateAroundY(v.vertex.xyz, _Rotation);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float3 dir = normalize(i.viewDir);
                float3 sunDir = normalize(_SunDirection);
                float y = dir.y;

                float upperT = saturate(y);
                half3 skyUpper = lerp(_HorizonColor, _SkyMidColor, pow(upperT, 0.28));
                skyUpper = lerp(skyUpper, _SkyTopColor, pow(upperT, 0.95));

                float lowerT = saturate(-y * 4.0);
                half3 skyColor = lerp(skyUpper, _GroundColor, lowerT);
                skyColor = lerp(_HorizonColor, skyColor, smoothstep(0.0, 0.045, abs(y)));

                float sunDot = saturate(dot(dir, sunDir));
                float horizonVis = smoothstep(-0.04, 0.06, y);
                float mieHalo = pow(sunDot, 16.0) * 0.14 + pow(sunDot, 128.0) * 0.42;
                float sunDisc = smoothstep(1.0 - _SunSize * 0.025, 1.0 - _SunSize * 0.005, sunDot);
                skyColor += _SunColor * (mieHalo + sunDisc * 1.8) * _SunIntensity * horizonVis;

                if (y > 0.0)
                {
                    float planetR = 12.0;
                    float cloudAlt = 1.05;
                    float sy = max(y, 0.012);
                    float rayLen = sqrt(planetR * planetR * sy * sy + 2.0 * planetR * cloudAlt + cloudAlt * cloudAlt) - planetR * sy;
                    float3 domePos = float3(dir.x * rayLen, 0.0, dir.z * rayLen);

                    float3 wind = float3(_Time.y * _CloudSpeed, 0.0, _Time.y * _CloudSpeed * 0.35);
                    float density = CloudDensityAt(domePos * 0.20, wind);

                    float3 sunOffset = float3(sunDir.x, 0.0, sunDir.z) * 0.26;
                    float shadowDensity = CloudDensityAt((domePos + sunOffset) * 0.20, wind);
                    float edgeLight = saturate(0.50 + (density - shadowDensity) * 2.4);
                    float topLight = smoothstep(0.05, 0.38, y) * 0.22;
                    float sunlit = saturate(edgeLight + topLight + pow(sunDot, 5.0) * 0.25);

                    float3 cirrusCoord = domePos * 0.13 * float3(1.8, 1.0, 0.7) + wind * 0.5;
                    float cirrusNoise = FbmSmooth(cirrusCoord + float3(29.1, 4.7, -11.3));
                    float cirrus = smoothstep(0.56, 0.74, cirrusNoise) * 0.26 * smoothstep(0.03, 0.24, y);

                    half3 cloudShade = lerp(_CloudShadowColor, _CloudLightColor, sunlit);
                    cloudShade += _SunColor * pow(sunDot, 14.0) * 0.18 * _SunIntensity;

                    float horizonFade = smoothstep(0.005, 0.065, y);
                    float totalCloud = saturate(density * horizonFade);

                    skyColor = lerp(skyColor, _CloudLightColor * 0.96, cirrus * (1.0 - totalCloud * 0.8));
                    skyColor = lerp(skyColor, cloudShade, totalCloud * 0.96);
                }

                return half4(skyColor * _Exposure, 1.0);
            }
            ENDCG
        }
    }
    Fallback Off
}
