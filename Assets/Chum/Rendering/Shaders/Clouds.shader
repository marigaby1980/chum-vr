// Draws the cloud layer into a panorama now and then; the sky, the sea and the haze all read that picture.
// u = bearing, v = square root of the elevation, so most of the detail sits low where the big towers stand.
Shader "Hidden/Chum/Clouds"
{
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            Name "Clouds"
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex CloudVert
            #pragma fragment CloudFrag
            #pragma multi_compile _ CHUM_DESKTOP
            #include "ChumCore.hlsl"
            TEXTURE3D(_ChumCloudNoise);
            float4 _ChumCloudDrift;     // kilometres travelled (x, z)

            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings CloudVert(uint id : SV_VertexID)
            {
                Varyings o;
                o.positionCS = GetFullScreenTriangleVertexPosition(id);
                o.uv = GetFullScreenTriangleTexCoord(id);
                return o;
            }

            static const float Low = 1.15, High = 3.6, Earth = 6360;

            /// p in kilometres, x and z on the map, y above the sea.
            float Density(float3 p, bool fine)
            {
                float h = (p.y - Low) / (High - Low);
                if (h <= 0 || h >= 1) return 0;
                float2 q = p.xz + _ChumCloudDrift.xy;
                half4 map = SAMPLE_TEXTURE2D_LOD(_ChumNoise, sampler_LinearRepeat, q / 31.0, 0);
                half patchy = SAMPLE_TEXTURE2D_LOD(_ChumNoise, sampler_LinearRepeat, q / 9.7 + 0.4, 0).g;
                float cover = saturate((map.r * 0.72 + patchy * 0.40 - 0.64 + _ChumCloudShape.x * 0.72) * 1.18 - 0.04 + _ChumCloudShape.z * 0.30);
                // Flat feet, round heads; the towers only grow where there is a lot of cloud.
                float tall = lerp(0.26, 1, saturate(cover * 1.25 - 0.15 + _ChumCloudShape.z * 0.5));
                float shape = saturate(h * 9) * saturate((tall - h) / (tall * 0.62));
                float2 n = SAMPLE_TEXTURE3D_LOD(_ChumCloudNoise, sampler_LinearRepeat, float3(q.x, p.y * 1.25, q.y) / 5.6, 0).rg;
                float d = saturate((n.x - (1 - cover * shape * 1.12)) / max(cover * shape, 0.05));
                d = d * d * (3 - 2 * d);
                if (fine && d > 0)
                {
                    float2 e = SAMPLE_TEXTURE3D_LOD(_ChumCloudNoise, sampler_LinearRepeat, float3(q.x, p.y, q.y) / 0.97 + 0.31, 0).rg;
                    d = saturate(d - (0.6 * e.y + 0.4 * e.x) * 0.52 * (1 - d) * (0.55 + h));
                }
                return d;
            }

            float Ring(float up, float height) { float r = Earth + 0.02; return -r * up + sqrt(r * r * (up * up - 1) + (Earth + height) * (Earth + height)); }

            half4 CloudFrag(Varyings i) : SV_Target
            {
                float a = (i.uv.x - 0.5) * TWO_PI, el = i.uv.y * i.uv.y * HALF_PI, s, c;
                float3 d;
                sincos(a, s, c); d.x = s; d.z = c;
                sincos(el, s, c); d.xz *= c; d.y = s;
                float from = Ring(d.y, Low), to = min(Ring(d.y, High), from + 26);
                #if defined(CHUM_DESKTOP)
                const int steps = 72, lit = 5;
                #else
                const int steps = 28, lit = 3;
                #endif
                float3 L = _ChumSky.w > 0.5 ? _ChumNight.xyz : _ChumSun.xyz;
                L = normalize(float3(L.x, max(L.y, 0.035), L.z));
                float ca = dot(d, L);
                // Two lobes: a bright silver edge towards the light and a soft return away from it.
                float g1 = 0.76, g2 = -0.22;
                float phase = lerp((1 - g2 * g2) / pow(max(1 + g2 * g2 - 2 * g2 * ca, 1e-3), 1.5), (1 - g1 * g1) / pow(max(1 + g1 * g1 - 2 * g1 * ca, 1e-3), 1.5), 0.42) * 0.25 * INV_PI;
                half3 top = ChumAmbient(half3(0, 1, 0)), bottom = ChumAmbient(half3(0, -1, 0)) * 0.8, light = _ChumCloudLight.rgb;
                float dt = (to - from) / steps, t = from + dt * frac(52.9829189 * frac(dot(i.positionCS.xy, float2(0.06711056, 0.00583715))));     // even noise: filtering hides it
                float passing = 1; half3 sum = 0; float mid = 0, weight = 0;
                for (int n = 0; n < steps; n++, t += dt)
                {
                    float r = sqrt((Earth + 0.02) * (Earth + 0.02) + t * t + 2 * (Earth + 0.02) * t * d.y);
                    float3 p = float3(d.x * t, r - Earth, d.z * t);
                    float k = Density(p, true) * _ChumCloudShape.y;
                    if (k <= 0.002) continue;
                    float depth = 0, st = 0.09;
                    for (int m = 0; m < lit; m++) { float3 o = L * st; depth += Density(p + o, m < 2) * st * 0.9; st *= 1.75; }
                    depth *= _ChumCloudShape.y * 5.5;
                    float h = saturate((p.y - Low) / (High - Low));
                    // Beer's law plus a gentler second term for light that has bounced about inside; dark powdery hollows.
                    float reach = exp(-depth) + 0.32 * exp(-depth * 0.22), powder = 1 - 0.55 * exp(-k * 7);
                    half3 src = light * (reach * powder * (phase * 5.2 + 0.20)) + lerp(bottom, top, 0.25 + 0.75 * h) * (0.62 + 0.25 * h);
                    float sigma = k * 7.5, step = exp(-sigma * dt);
                    sum += src * (passing * (1 - step));
                    mid += t * passing * (1 - step); weight += passing * (1 - step);
                    passing *= step;
                    if (passing < 0.01) { passing = 0; break; }
                }
                // Distance takes the contrast out of the far ones.
                float away = weight > 0 ? mid / weight : from;
                half fade = exp(-away * (0.030 + 0.03 * _ChumCloudShape.z));
                half3 air = ChumSkyColor(float3(d.x, max(d.y, 0.01), d.z));
                sum = lerp(air * (1 - passing), sum, fade);

                // Mares' tails, far above.
                float hi = Ring(d.y, 9);
                float2 q = d.xz * hi / 70 + _ChumCloudDrift.xy * 0.006;
                half wisp = SAMPLE_TEXTURE2D_LOD(_ChumNoise, sampler_LinearRepeat, float2(q.x * 0.7 + q.y * 0.3, q.y * 2.6 - q.x), 0).r * SAMPLE_TEXTURE2D_LOD(_ChumNoise, sampler_LinearRepeat, q * 0.45 + 0.2, 0).g;
                half tail = smoothstep(0.30, 0.75, wisp) * 0.34 * saturate(d.y * 5) * (1 - _ChumCloudShape.z);
                sum += (light * (0.16 + phase * 0.9) + top * 0.4) * tail * passing; passing *= 1 - tail;
                return half4(sum, passing);
            }
            ENDHLSL
        }
    }
}
