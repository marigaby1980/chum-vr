// Everything at infinity: air, sun, moon, stars, clouds, and below the horizon the water nobody can see the bottom of.
Shader "Chum/Sky"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Background" "Queue" = "Geometry+450" }
        Pass
        {
            Name "Sky"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex SkyVert
            #pragma fragment SkyFrag
            #pragma multi_compile _ CHUM_DESKTOP
            #pragma multi_compile_instancing
            #include "ChumCore.hlsl"

            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings SkyVert(Attributes i)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.dir = i.positionOS.xyz;
                o.positionCS = TransformWorldToHClip(_WorldSpaceCameraPos + i.positionOS.xyz * 1000);
                o.positionCS.z = UNITY_RAW_FAR_CLIP_VALUE * o.positionCS.w + (UNITY_RAW_FAR_CLIP_VALUE < 0.5 ? 1e-7 : -1e-7) * o.positionCS.w;
                return o;
            }

            half3 Stars(float3 d)
            {
                // Slow turn round the pole, so the night passes.
                float a = _ChumTime.y * 0.2618, s, c; sincos(a, s, c);
                float3 q = float3(d.x * c - d.y * s, d.x * s + d.y * c, d.z);
                half3 sum = 0;
                for (int k = 0; k < 2; k++)
                {
                    float grid = k == 0 ? 34 : 88;
                    float3 m = abs(q); float2 uv; float face;
                    if (m.x > m.y && m.x > m.z) { uv = q.yz / m.x; face = q.x > 0 ? 1 : 2; } else if (m.y > m.z) { uv = q.xz / m.y; face = q.y > 0 ? 3 : 4; } else { uv = q.xy / m.z; face = q.z > 0 ? 5 : 6; }
                    float2 cell = floor(uv * grid), f = uv * grid - cell - 0.5, id = cell + face * 71.3 + k * 311;
                    float h = ChumHash(id);
                    if (h < (k == 0 ? 0.72 : 0.80)) continue;
                    float2 at = (float2(ChumHash(id + 3.1), ChumHash(id + 7.7)) - 0.5) * 0.7;
                    float size = (k == 0 ? 0.045 : 0.075) * (0.6 + ChumHash(id + 1.3)), r = length(f - at);
                    half tw = 0.8 + 0.2 * sin(CHUM_TIME * (2 + 5 * h) + h * 90);
                    half3 tint = lerp(half3(1, 0.82, 0.62), half3(0.72, 0.85, 1.2), ChumHash(id + 9.9));
                    sum += tint * tw * exp(-r * r / (size * size)) * (k == 0 ? 0.75 : 0.28) * pow(h, 6);
                }
                float band = dot(q, normalize(float3(0.5, 0.25, 0.83)));
                half cloud = SAMPLE_TEXTURE2D_LOD(_ChumNoise, sampler_LinearRepeat, q.xy * 0.9 + q.z * 0.4, 0).r;
                sum += half3(0.016, 0.017, 0.026) * exp(-band * band * 14) * cloud * cloud;
                return sum;
            }

            /// Straight pieces between random points, which is what lightning is made of. Returns place and slope.
            float2 Zig(float y, float f, float seed) { float u = y * f, c = floor(u), a = ChumHash(float2(c, seed)), b = ChumHash(float2(c + 1, seed)); return float2(lerp(a, b, u - c) - 0.5, (b - a) * f); }

            /// Where the trunk (k = 0) or one of its arms is at a height. An arm leaves the trunk where the trunk is and only then goes its own way.
            float Path(float y, float seed, int k, float t, float lean)
            {
                float fine = Zig(y, 47, seed + 7).x;
                if (k > 0) fine = lerp(fine, Zig(y, 47, seed + 7 + k).x, saturate(t * 14));
                return Zig(y, 4.3, seed).x * 0.26 + Zig(y, 13, seed + 3).x * 0.075 + fine * 0.018 + lean * max(t, 0);
            }

            /// The strike itself: one solid jagged path out of the glowing cloud down to the sea, with arms that leave it. x core, y glow.
            half2 Strike(float3 d)
            {
                float2 b = normalize(_ChumFlash.xz + 1e-4);
                float ahead = dot(d.xz, b);
                if (ahead < 0.25) return 0;
                float x = dot(d.xz, float2(b.y, -b.x)) / ahead, y = d.y / ahead, seed = floor(frac(dot(_ChumFlash.xz, float2(37.7, 91.3))) * 89);
                if (y > 0.80 || abs(x) > 0.9) return 0;
                float2 way = Zig(y, 4.3, seed) * 0.26 + Zig(y, 13, seed + 3) * 0.075;
                half2 light = 0;
                for (int k = 0; k < 5; k++)
                {
                    float top = k == 0 ? 0.80 : 0.50 - 0.095 * k, foot = k == 0 ? -0.05 : top - 0.10 - 0.05 * ChumHash(float2(seed, k)), t = top - y;
                    if (t < 0 || y < foot) continue;
                    float lean = k == 0 ? 0 : (k & 1) ? 0.95 : -0.80;
                    float2 path = float2(Path(y, seed, k, t, lean), way.y + Zig(y, 47, seed + 7 + k).y * 0.018 - lean);
                    // Measured across the path, not along the horizon: the line keeps its width where it runs level.
                    float off = abs(x - path.x) / sqrt(1 + path.y * path.y);
                    half thin = k == 0 ? 1 : 0.62 * saturate(1.25 - t / (top - foot)), born = k == 0 ? smoothstep(0.62, 0.44, y) : 1;
                    float wide = 0.0034 * thin + 0.0004;
                    // Close to the line the true distance to it, so that its joints are round.
                    if (off < 0.02) { off = abs(x - path.x); for (int j = 1; j < 4; j++) { float h = wide * 0.55 * j; off = min(off, min(length(float2(x - Path(y + h, seed, k, t - h, lean), h)), length(float2(x - Path(y - h, seed, k, t + h, lean), h)))); } }
                    light.x += smoothstep(wide * 1.5, wide * 0.75, off) * thin * born;
                    light.y += (0.60 * exp(-off * 170) + 0.42 * exp(-off * 60) + 0.13 * exp(-off * 13)) * thin * (0.35 + 0.65 * born) * saturate(t * 6);
                }
                return light;
            }

            half4 SkyFrag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 d = normalize(i.dir);
                float height = max(_WorldSpaceCameraPos.y - _ChumEye.x, 0.02);
                bool under = _WorldSpaceCameraPos.y < _ChumEye.x;
                half3 c;
                if (d.y < 0)
                {
                    // The sea bed is out of reach: this is what the ocean surface finds behind itself, haze included.
                    float s = under ? 220 : min(height / max(-d.y, 1e-4), 60000);
                    half3 through, add;
                    if (under) ChumMedium(_WorldSpaceCameraPos + d * s, _ChumEye.x, through, add);
                    else
                    {
                        float3 at = _WorldSpaceCameraPos + d * s;
                        float3 deep = _WorldSpaceCameraPos + d * (s * (height + 40) / height);
                        ChumMedium(float3(deep.x, min(deep.y, _ChumEye.x - 40), deep.z), _ChumEye.x, through, add);
                        // Past the last ring of the sea mesh there is no surface left to add its mirror, so add it here.
                        half far = saturate((s - 2150) / 200);
                        UNITY_BRANCH
                        if (far > 0)
                        {
                            half3 seen, air;
                            ChumMedium(at + float3(0, 0.05, 0), 0, seen, air);
                            add = lerp(add, ChumSkyColor(float3(d.x, 0.22, d.z)) * 0.62 * seen + air, far);
                        }
                    }
                    c = add;
                }
                else
                {
                    c = ChumSkyColor(d);
                    half stars = _ChumNight.w;
                    if (stars > 0.01) c += Stars(d) * (stars * saturate(d.y * 5));
                    float3 body = _ChumSky.w > 0.5 ? _ChumNight.xyz : _ChumSun.xyz;
                    float ca = dot(d, body), ang = acos(clamp(ca, -1, 1));
                    if (_ChumSky.w < 0.5)
                    {
                        // Twice its true width: people remember the sun larger than it is.
                        half disc = smoothstep(0.0098, 0.0082, ang);
                        c += _ChumDisc.rgb * (disc + 0.020 * exp(-ang * 26) + 0.0035 * exp(-ang * 7));
                    }
                    if (_ChumNight.y > -0.05)
                    {
                        float am = acos(clamp(dot(d, _ChumNight.xyz), -1, 1));
                        float3 mr = normalize(cross(float3(0, 1, 0), _ChumNight.xyz)), mu = cross(_ChumNight.xyz, mr);
                        float2 q = float2(dot(d, mr), dot(d, mu)) / 0.020;
                        half disc = smoothstep(1.03, 0.97, length(q));
                        half seas = SAMPLE_TEXTURE2D_LOD(_ChumNoise, sampler_LinearRepeat, q * 0.16 + 0.31, 0).r;
                        half3 face = half3(1.0, 0.97, 0.88) * (0.55 + 0.75 * smoothstep(0.25, 0.7, seas));
                        half show = lerp(0.25, 1, _ChumTime.w);
                        c = lerp(c, c + face * 1.55, disc * show);
                        c += half3(0.42, 0.55, 0.78) * (show * (0.10 * exp(-am * 13) + 0.05 * exp(-am * 3.5))) * _ChumTime.w;
                    }
                    // The panorama of clouds is coarser than the screen: two small noises fray its smooth rims into billows and shreds. Little puffs
                    // that float alone are left out; a coarse mip of the panorama knows how much cloud there is round about.
                    float2 q = d.xz / (d.y + 0.35);
                    half3 rag = SAMPLE_TEXTURE2D_LOD(_ChumNoise, sampler_LinearRepeat, q * 0.9 + _ChumCloudShape.w, 0).rgb - 0.5;
                    #if defined(CHUM_QUEST)
                    half3 shred = rag.gbr;
                    #else
                    half3 shred = SAMPLE_TEXTURE2D_LOD(_ChumNoise, sampler_LinearRepeat, q * 3.7, 0).rgb - 0.5;
                    #endif
                    half4 cloud = ChumCloudLayer(normalize(d + float3(rag) * 0.030 + float3(shred) * 0.013), 0);
                    half much = 1 - ChumCloudLayer(d, 5).a + rag.b * 0.30, rim = cloud.a * (1 - cloud.a) * 4; // frayed, or the big pixels of that mip cut the cloud off along a ruler
                    half bite = saturate(rim * (0.55 + shred.g * 2.6 + rag.r * 1.4)) * 0.75;
                    cloud = lerp(half4(0, 0, 0, 1), cloud, smoothstep(0.10, 0.34, much) * (1 - bite));
                    half silver = exp(-ang * 5) * saturate(cloud.a * (1 - cloud.a) * 4);
                    c = c * cloud.a + cloud.rgb * (1 + silver * 0.8);
                    if (_ChumFlash.w > 0.01) { half2 bolt = Strike(d); c += ChumFlashGlow(d) + _ChumFlash.w * (half3(0.86, 0.92, 1.1) * bolt.x * 9 + half3(0.42, 0.60, 1.25) * bolt.y); }
                    // The same haze as everything else, seen all the way out.
                    // An eye inside the crest of a wave is under water and yet above the horizon: over it is the sky, through what is left of the crest.
                    half low = under ? 1 : exp(-d.y * 14);
                    UNITY_BRANCH
                    if (low > 0.004)
                    {
                        half3 through, air;
                        ChumMedium(_WorldSpaceCameraPos + d * 14000, under ? _ChumEye.x : 0, through, air);
                        c = lerp(c, c * through + air, low);
                    }
                }
                #if defined(CHUM_QUEST)
                c = ChumFinish(c) + (ChumHash(i.positionCS.xy) - 0.5) / 180;
                #endif
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
}
