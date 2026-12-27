// Ray-traced inkjet printer, modelled on the HP DeskJet 2855e, a family of raccoons (RaccoonPS) and a Doberman in a tuxedo (LouiePS). Compiled ahead of time into Shaders/*.cso.
cbuffer Frame : register(b0)
{
    float Time; uint PassNo; uint FrameNo; float TexSize;
    float Weight; float Res; float Seed; float Pad;
    float3 Glow; float Style;   // from the chosen skin; Style: 1 Christmas, 2 hacker, 3 black with ink in the colour of Glow
};
Texture2D CaseTex : register(t0);   // R = tone, GB = surface slope, A = roughness
Texture2D FloorTex : register(t1);
SamplerState Wrap : register(s0);

static const float Extent = 8;      // world units covered by one texture
static const float FloorY = -1.12;
float4 FullscreenVS(uint id : SV_VertexID) : SV_Position
{
    return float4(id == 1 ? 3 : -1, id == 2 ? 3 : -1, 0, 1);
}

// ---------- texture generation (tileable) ----------
float Hash2(uint2 p, uint s)
{
    uint h = p.x * 374761393u + p.y * 668265263u + s * 2246822519u;
    h = (h ^ (h >> 13)) * 1274126177u;
    return ((h ^ (h >> 16)) & 0xffffff) / 16777215.0;
}
float Noise(float2 uv, uint2 period, uint s)
{
    float2 p = uv * period, f = frac(p);
    uint2 i = (uint2)floor(p) % period, j = (i + 1) % period;
    f = f * f * (3 - 2 * f);
    return lerp(lerp(Hash2(i, s), Hash2(uint2(j.x, i.y), s), f.x), lerp(Hash2(uint2(i.x, j.y), s), Hash2(j, s), f.x), f.y);
}
float Height(float2 uv)
{
    float brushed = Noise(uv, uint2(48, 4096), 1) * 0.6 + Noise(uv, uint2(160, 8192), 2) * 0.4;
    float fine = Noise(uv, uint2(2048, 2048), 3) * 0.5 + Noise(uv, uint2(6000, 6000), 4) * 0.5;
    return brushed * 0.7 + fine * 0.3;
}
float4 TextureGenPS(float4 pos : SV_Position) : SV_Target
{
    float2 uv = pos.xy / TexSize;
    float e = 1.0 / 8192;
    float h = Height(uv);
    float2 slope = float2(Height(uv + float2(e, 0)) - h, Height(uv + float2(0, e)) - h);
    float cloud = 0, a = 0.5;
    uint per = 8;
    [loop] for (uint k = 0; k < 6; k++) { cloud += a * Noise(uv, per.xx, 10 + k); a *= 0.5; per *= 2; }
    // A trace of per-texture grain keeps every copy in video memory genuinely different.
    float grain = (Hash2((uint2)pos.xy, (uint)Seed + 99) - 0.5) / 128;
    return saturate(float4(lerp(h, cloud, 0.5) + grain, slope * 0.5 + 0.5, cloud));
}

// ---------- scene ----------
static uint Rng;
float Rand()
{
    Rng = Rng * 747796405u + 2891336453u;
    uint w = ((Rng >> ((Rng >> 28) + 4)) ^ Rng) * 277803737u;
    return ((w >> 22) ^ w) * 2.3283064365e-10;
}
float3 RandDir()
{
    float z = Rand() * 2 - 1, a = Rand() * 6.2831853, r = sqrt(saturate(1 - z * z));
    return float3(r * cos(a), r * sin(a), z);
}
// The printer: 1 unit is 250 mm. x to the right, y up from the table, front at -z.
static float Yaw, PageEnd, CarX;
static const float PageOut = -1.53, PrintLine = -0.42;
static const float HeadPark = 0.36;

void Animate()
{
    Yaw = sin(Time * 0.45) * 0.62 + 0.10;
    float line46 = saturate(frac(Time / 11) * 11 / 9) * 46, n = floor(line46), f = line46 - n;
    float sweep = smoothstep(0, 0.75, f);
    CarX = lerp(-HeadPark, HeadPark, fmod(n, 2) > 0.5 ? 1 - sweep : sweep);   // the ink head goes across...
    PageEnd = lerp(PrintLine, PageOut, (n + smoothstep(0.75, 1, f)) / 46);    // ...then the paper moves up one line
}
float RBox(float3 p, float3 h, float r)
{
    float3 q = abs(p) - h + r;
    return length(max(q, 0)) + min(max(q.x, max(q.y, q.z)), 0) - r;
}
float RRect(float2 p, float2 h, float r)
{
    float2 q = abs(p) - h + r;
    return length(max(q, 0)) + min(max(q.x, q.y), 0) - r;
}
void Add(inout float2 a, float d, float id) { if (d < a.x) a = float2(d, id); }
float Sheet(float3 p, float lead, float y)
{
    p.y -= y + 0.05 * p.x * p.x;
    float back = min(lead + 1.10, PrintLine);
    return max(RBox(p - float3(0, 0, (lead + back) * 0.5), float3(0.432, 0.0022, max(back - lead, 0.001) * 0.5), 0.001), 0);
}
// Materials: 1 case, 2 inside, 3 trays, 4 page being printed, 5 finished page, 6 blank paper, 7 ink head
float2 Map(float3 p)
{
    float2 a = float2(1e3, 0);
    float base = RBox(p - float3(0, 0.236, 0), float3(0.85, 0.232, 0.608), 0.05);
    base = max(base, -RBox(p - float3(0, 0.170, -0.55), float3(0.50, 0.088, 0.42), 0.02));                    // paper exit
    base = max(base, -max(abs(RRect(p.xy - float2(0, 0.358), float2(0.52, 0.066), 0.02)) - 0.004, abs(p.z + 0.608) - 0.012)); // ink door
    Add(a, base, 1);
    float lid = RBox(p - float3(0, 0.546, 0), float3(0.85, 0.070, 0.608), 0.045);
    lid = max(lid, -max(abs(p.x + 0.44) - 0.004, abs(p.y - 0.616) - 0.014));                                  // scanner lid edge
    Add(a, lid, 1);
    Add(a, RBox(p - float3(0, 0.40, 0.25), float3(0.825, 0.18, 0.33), 0.02), 2);
    Add(a, RBox(p - float3(0, 0.472, 0), float3(0.825, 0.02, 0.585), 0.01), 2);
    Add(a, RBox(p - float3(0, 0.058, -0.86), float3(0.46, 0.012, 0.33), 0.008), 3);                           // output tray
    Add(a, RBox(p - float3(0, 0.054, -1.34), float3(0.24, 0.008, 0.22), 0.006), 3);
    Add(a, RBox(p - float3(0, 0.080, -1.565), float3(0.24, 0.045, 0.010), 0.008), 3);
    Add(a, Sheet(p, PageOut, 0.088), 5);
    if (PageEnd < PrintLine - 0.004) Add(a, Sheet(p, PageEnd, 0.096), 4);
    Add(a, RBox(p - float3(CarX, 0.185, -0.36), float3(0.115, 0.055, 0.05), 0.012), 7);
    Add(a, RBox(p - float3(0, 0.215, -0.33), float3(0.50, 0.010, 0.010), 0.008), 3);                          // rail
    float3 q = p - float3(0, 0.58, 0.47);                                                                     // rear paper feeder, leaning back
    q.yz = float2(0.940 * q.y + 0.342 * q.z, -0.342 * q.y + 0.940 * q.z);
    Add(a, RBox(q - float3(0, 0.23, 0.030), float3(0.50, 0.25, 0.014), 0.012), 1);
    Add(a, RBox(q - float3(0, 0.33, 0.002), float3(0.432, 0.33, 0.008), 0.002), 6);
    Add(a, RBox(q - float3(0.455, 0.10, -0.004), float3(0.016, 0.10, 0.024), 0.008), 3);
    Add(a, RBox(q - float3(-0.455, 0.10, -0.004), float3(0.016, 0.10, 0.024), 0.008), 3);
    if (Style == 1) // a Santa hat on the scanner lid: 8 is white trim, 9 red felt
    {
        float3 h = p - float3(0.47, 0.616, -0.18);
        Add(a, length(float2(max(length(h.xz) - 0.155, 0), h.y - 0.030)) - 0.034, 8);
        float up = saturate(h.y / 0.36), bend = 0.30 * up * up;
        float3 c = h - float3(bend, 0, 0);
        Add(a, max(length(c.xz) - lerp(0.150, 0.018, up), max(h.y - 0.36, -h.y)) * 0.6, 9);
        Add(a, length(h - float3(0.30, 0.355, 0)) - 0.052, 8);
    }
    return a;
}
// ---------- the raccoons ----------
// Drawn in the printer's place by RaccoonPS, with the same lights, bounces and textures. A mother in a trash can eats pizza;
// her two kits have a doughnut and a fish bone. Each raccoon is about 1 unit tall before scaling, sits on y = 0 and faces -z.
static float3 Pose[3];   // hands raised 0..1, jaw open, bites taken
static float2 Look[3];   // head: turn, tilt
static float Blink[3];
static const float3 Seat[3] = { float3(0, 0.36, 0.10), float3(-0.76, 0, -0.40), float3(0.80, 0, -0.42) };
static const float2 Face[3] = { float2(0.999, 0.04), float2(0.921, -0.389), float2(0.921, 0.389) }; // cos, sin of the way each one faces
static const float Tall[3] = { 1.12, 0.66, 0.62 };

float Ell(float3 p, float3 r) { float k = length(p / r); return k * (k - 1) / max(length(p / (r * r)), 1e-4); }
float SMin(float a, float b, float k) { float h = max(k - abs(a - b), 0) / k; return min(a, b) - h * h * k * 0.25; }
float Rod(float3 p, float3 a, float3 b, float ra, float rb)
{
    float3 pa = p - a, ba = b - a;
    float h = saturate(dot(pa, ba) / dot(ba, ba));
    return length(pa - ba * h) - lerp(ra, rb, h);
}
void AnimateRaccoons()
{
    Yaw = sin(Time * 0.35) * 0.30;
    [unroll] for (int i = 0; i < 3; i++)
    {
        float t = Time * (1 + 0.07 * i) + i * 3.1, c = frac(t / 10), b = c * 4.6;
        float up = c > 0.87 ? 0 : smoothstep(0.02, 0.30, frac(b)) * (1 - smoothstep(0.78, 0.98, frac(b)));   // four bites, then a fresh one
        Pose[i] = float3(up, up > 0.85 ? 0.5 + 0.5 * sin(t * 16) : (0.5 + 0.5 * sin(t * 13)) * 0.45, c > 0.93 ? 0 : floor(b + 0.35));
        Look[i] = float2(sin(t * 0.7) * 0.22 * (1 - up), sin(t * 1.1 + i) * 0.10 + sin(t * 8) * 0.012);
        Blink[i] = step(0.965, frac(t * 0.31)) + step(0.985, frac(t * 0.31 + 0.93));
    }
}
float3 ToCoon(float3 p, int i) { p -= Seat[i]; return float3(Face[i].x * p.x + Face[i].y * p.z, p.y, -Face[i].y * p.x + Face[i].x * p.z) / Tall[i]; }
float3 HeadSpace(float3 p, int i)
{
    p -= float3(0, 0.765, -0.05);
    float s, c;
    sincos(Look[i].x, s, c); p.xz = float2(c * p.x - s * p.z, s * p.x + c * p.z);
    sincos(Look[i].y, s, c); p.xy = float2(c * p.x - s * p.y, s * p.x + c * p.y);
    return p;
}
float3 Hand(int i) { return lerp(float3(0.115, 0.385, -0.345), i == 0 ? float3(0.108, 0.495, -0.385) : float3(0.080, 0.585, -0.385), Pose[i].x); }
float3 Held(int i) { float3 h = Hand(i); return float3(0, h.y + (i == 0 ? 0.020 : 0.045), h.z - (i == 0 ? 0.012 : 0.035)); }
float Food(float3 p, int i)
{
    float n = Pose[i].z;
    if (i == 0) // a pizza slice, point up
    {
        float d = max(max(abs(p.z) - 0.013, abs(p.x) * 0.92 + (p.y - 0.19) * 0.39), -p.y - 0.11);
        d = max(d, 0.075 - length(p.xy - float2(0, 0.245 - n * 0.055)));
        d = max(d, p.y - 0.245 + n * 0.055);
        return min(d, Rod(p, float3(-0.115, -0.115, 0), float3(0.115, -0.115, 0), 0.024, 0.024));
    }
    if (i == 1) // a doughnut
    {
        float d = length(float2(length(p.xy - float2(0, 0.03)) - 0.105, p.z)) - 0.048;
        return max(d, (n < 0.5 ? 0 : 0.035 + n * 0.033) - length(p - float3(0, 0.185, -0.03)));
    }
    float d = Rod(p, float3(-0.20, 0.03, 0), float3(0.22, 0.03, 0), 0.012, 0.009); // a fish bone
    float3 r = p - float3(clamp(round(p.x / 0.055), -2, 3) * 0.055, 0.03, 0);
    d = min(d, Rod(r, float3(0.012, -0.072 + abs(p.x) * 0.1, 0), float3(0.012, 0.072 - abs(p.x) * 0.1, 0), 0.008, 0.008));
    d = min(d, max(Ell(p - float3(-0.225, 0.03, 0), float3(0.085, 0.068, 0.030)), 0.017 - length(p - float3(-0.240, 0.048, -0.030))));
    return min(d, max(abs(p.z) - 0.008, max(abs(p.y - 0.03) - (p.x - 0.19) * 0.9, abs(p.x - 0.235) - 0.045)) * 0.7);
}
static const float TailR = 0.355;
float TailAlong(float3 p, int i) { return atan2(i == 1 ? -p.x : p.x, p.z); }
// Materials, plus 10 for each raccoon: 10 fur, 11 paws, 12 eyes, 13 nose, 14 tail, 15 food
float2 Coon(float3 p, int i)
{
    float3 m = float3(abs(p.x), p.yz), h = HeadSpace(p, i), mh = float3(abs(h.x), h.yz), hand = Hand(i);
    float2 a = float2(1e3, 0);
    float fur = SMin(Ell(p - float3(0, 0.33, 0.04), float3(0.245, 0.33, 0.215)), Ell(p - float3(0, 0.24, -0.01), float3(0.265, 0.24, 0.225)), 0.06);
    float head = Ell(h, float3(0.245, 0.205, 0.195));
    head = SMin(head, Ell(mh - float3(0.165, -0.050, -0.020), float3(0.115, 0.095, 0.105)), 0.05);   // fluffy cheeks
    head = SMin(head, Ell(h - float3(0, -0.052, -0.195), float3(0.078, 0.052, 0.115)), 0.05);        // snout
    head = SMin(head, Ell(h - float3(0, -0.105 - 0.028 * Pose[i].y, -0.170), float3(0.052, 0.026, 0.085)), 0.02); // jaw
    float ear = max(Ell(mh - float3(0.165, 0.175, 0.010), float3(0.078, 0.100, 0.042)), -Ell(mh - float3(0.163, 0.180, -0.045), float3(0.050, 0.070, 0.045)));
    head = SMin(head, ear, 0.02);
    fur = SMin(fur, head, 0.07);
    fur = SMin(fur, Rod(m, float3(0.185, 0.50, -0.05), float3(0.255, 0.37, -0.20), 0.075, 0.060), 0.05);
    fur = SMin(fur, Rod(m, float3(0.255, 0.37, -0.20), hand, 0.058, 0.040), 0.03);
    if (i > 0) fur = SMin(fur, Ell(m - float3(0.180, 0.135, -0.090), float3(0.110, 0.135, 0.165)), 0.04);
    fur -= 0.0035 * sin(h.x * 95 + 4 * sin(p.y * 21)) * sin(p.y * 47 + 3 * sin(p.x * 33)) * sin(p.z * 90 + 2); // tufts
    Add(a, fur, 10);
    float paw = Ell(m - hand, float3(0.042, 0.036, 0.040));
    float3 f = m - hand - float3(-0.022, 0.012, -0.018);
    f.y = abs(abs(f.y) - 0.020);
    paw = SMin(paw, Rod(f, float3(0.02, 0.010, 0), float3(-0.040, 0.010, -0.034), 0.013, 0.009), 0.012);  // fingers
    if (i > 0)
    {
        paw = min(paw, Ell(m - float3(0.180, 0.045, -0.255), float3(0.062, 0.045, 0.110)));
        float3 q = float3((i == 1 ? -1 : 1) * p.x, p.y - 0.085, p.z);
        float along = clamp(atan2(q.x, q.z), 0, 2.15);
        float3 near = float3(sin(along) * TailR, 0, cos(along) * TailR);
        Add(a, (length(q - near) - lerp(0.060, 0.088, sin(along * 1.35)) + 0.004 * sin(q.x * 90) * sin(q.y * 80) * sin(q.z * 85)) * 0.9, 14);
    }
    Add(a, paw, 11);
    Add(a, length(mh - float3(0.094, 0.012, -0.158 + 0.045 * Blink[i])) - 0.041, 12);
    Add(a, Ell(h - float3(0, -0.030, -0.303), float3(0.036, 0.027, 0.026)), 13);
    Add(a, Food(p - Held(i), i) * 0.9, 15);
    a.y += i * 10;
    return a;
}
// The mother's tail comes over the rim of the can and hangs down its side. Returns the distance, and how far along
float2 HungTail(float3 p)
{
    float hang = max(0.76 - p.y, 0);
    p.x -= 0.10 * hang * sin(Time * 1.3);
    float2 q = p.xy - float2(0.46, 0.76);
    float s, away;
    if (q.y > 0) { away = length(q) - 0.125; s = 0.20 - 0.125 * atan2(q.y, q.x) / 1.5708; }
    else { away = abs(q.x) - 0.125; s = q.x > 0 ? 0.20 + hang : 0; }
    float thick = lerp(0.055, 0.100, saturate(s * 2.2)) - 0.075 * saturate((s - 0.52) * 6) ;
    float over = max(s - 0.68, 0);
    float d = length(float3(away, p.z - 0.10, over)) - thick;
    if (q.y <= 0 && q.x < 0) d = max(d, 0.12);
    return float2(d * 0.8 + 0.003 * sin(p.x * 80) * sin(p.y * 75) * sin(p.z * 85), s);
}
float Crumple(float3 p, float r) { return (length(p) - r + r * 0.16 * (sin(p.x * 4.1 / r + 1) * sin(p.y * 3.7 / r) + sin(p.z * 4.6 / r + p.x * 3 / r) * 0.7)) * 0.6; }
// More materials: 40 galvanized steel, 41 bin bag, 42 paper, 43 tin can, 44 inside of the can
float2 MapRaccoons(float3 p)
{
    float2 a = float2(1e3, 0);
    [unroll] for (int i = 0; i < 3; i++)
    {
        float3 q = ToCoon(p, i);
        float ball = length(q - float3(0, 0.50, -0.04)) - 0.68;
        if (ball > 0.12) Add(a, ball * Tall[i], 0);
        else { float2 c = Coon(q, i); Add(a, c.x * Tall[i], c.y); }
    }
    float ring = length(p.xz), side = max(max(ring - 0.70, p.y - 1.0), -p.y);
    if (side > 0.1) Add(a, side, 0);
    else
    {
        float ribs = cos(atan2(p.x, p.z) * 26) * smoothstep(0.07, 0.11, p.y) * smoothstep(0.68, 0.64, p.y) * (1 - 0.9 * smoothstep(0.03, 0.015, abs(p.y - 0.37)));
        float3 dent = p - float3(-0.22, 0.30, -0.36);
        float wall = ring - 0.365 - 0.070 * p.y + 0.035 * exp(-28 * dot(dent, dent)) - 0.0065 * ribs;
        Add(a, max(abs(wall) - 0.007, abs(p.y - 0.37) - 0.355) * 0.85, 40);
        Add(a, length(float2(ring - 0.418, p.y - 0.725)) - 0.017, 40);
        Add(a, length(float2(ring - 0.372, p.y - 0.020)) - 0.015, 40);
        float3 g = float3(abs(p.x) - 0.405, p.y - 0.52, p.z);
        Add(a, length(float2(length(g.xz * float2(1.4, 1)) - 0.085, g.y)) - 0.011, 40);
        Add(a, Crumple(p - float3(0.02, 0.44, 0.02), 0.31) , 41);
        Add(a, Crumple(p - float3(0.295, 0.735, -0.14), 0.075), 42);
        float3 t = p - float3(-0.31, 0.76, -0.02);
        t.xy = float2(0.90 * t.x + 0.43 * t.y, -0.43 * t.x + 0.90 * t.y);
        Add(a, max(length(t.xz) - 0.055, abs(t.y) - 0.085) - 0.004, 43);
        Add(a, HungTail(p).x, 14);
    }
    float bag = length(p - float3(-0.62, 0.30, 0.52)) - 0.48;
    if (bag > 0.1) Add(a, bag, 0);
    else
    {
        float3 b = p - float3(-0.62, 0.22, 0.52);
        float pleats = 0.018 * sin(atan2(b.x, b.z) * 9 + sin(b.y * 14)) * saturate(b.y * 3 + 0.8);
        Add(a, SMin(Ell(b, float3(0.33, 0.27, 0.31)) + pleats, Rod(b, float3(0, 0.22, 0), float3(0.02, 0.36, 0), 0.03, 0.085) + pleats, 0.08) * 0.75, 41);
    }
    float front = RBox(p - float3(0, 0.08, -0.88), float3(0.75, 0.16, 0.30), 0.02);
    if (front > 0.08) Add(a, front, 0);
    else
    {
        float3 l = p - float3(0.08, 0.055, -0.84); // the lid
        l.yz = float2(0.990 * l.y + 0.139 * l.z, -0.139 * l.y + 0.990 * l.z);
        float r = length(l.xz), dome = 0.045 * (1 - r * r / 0.0841) + 0.006 * cos(r * 62);
        Add(a, max(abs(l.y - dome) - 0.006, r - 0.29) * 0.7, 40);
        Add(a, length(float2(r - 0.29, l.y)) - 0.014, 40);
        Add(a, max(length(float2(length(l.xy - float2(0, 0.045)) - 0.065, l.z)) - 0.010, 0.04 - l.y), 40);
        float3 t = p - float3(-0.40, 0.062, -0.93);
        t.xz = float2(0.80 * t.x + 0.60 * t.z, -0.60 * t.x + 0.80 * t.z);
        Add(a, max(max(length(t.yz) - 0.060, abs(t.x) - 0.090), -max(length(t.yz) - 0.054, -t.x - 0.02)), 43);
        Add(a, Crumple(p - float3(0.52, 0.068, -0.92), 0.070), 42);
    }
    return a;
}
float3 Fur(float3 p, int i) // which hair is which colour
{
    float3 grey = float3(0.200, 0.190, 0.180), dark = float3(0.014, 0.012, 0.012), white = float3(0.62, 0.60, 0.56);
    float3 h = HeadSpace(p, i), c = grey;
    float mx = abs(h.x), front = smoothstep(0.03, -0.03, h.z);
    float belly = length((p.xy - float2(0, 0.30)) / float2(0.165, 0.250));
    c = lerp(c, float3(0.42, 0.38, 0.33), smoothstep(1.1, 0.75, belly) * smoothstep(0, -0.06, p.z));
    c = lerp(c, dark, smoothstep(0.16, 0.06, length(float3(abs(p.x), p.yz) - Hand(i))));
    float onHead = smoothstep(1.08, 1.0, length(h / float3(0.32, 0.30, 0.36)));
    float3 f = grey * 1.05;
    float slope = h.y + 0.42 * max(mx - 0.07, 0);
    f = lerp(f, white, front * smoothstep(1.08, 0.90, length(float2(mx - 0.125, slope - 0.072) / float2(0.150, 0.062))));                       // brows
    f = lerp(f, white, front * smoothstep(1.08, 0.90, length(float2(mx - 0.055, h.y + 0.085) / float2(0.150, 0.070))));                         // muzzle and cheeks
    f = lerp(f, dark, front * smoothstep(1.08, 0.94, length(float2(mx - 0.125, slope - 0.008) / float2(0.118, 0.056))));                        // the mask
    f = lerp(f, dark * 2, front * smoothstep(0.028, 0.016, mx) * smoothstep(-0.05, -0.03, h.y) * smoothstep(0.19, 0.12, h.y));                  // down the nose
    float ear = smoothstep(0.150, 0.170, h.y) * smoothstep(0.085, 0.100, mx);
    f = lerp(f, length((float2(mx, h.y) - float2(0.163, 0.180)) / float2(0.052, 0.074)) < 1 && h.z < 0.01 ? dark * 3 : white, ear);
    return lerp(c, f, onHead);
}
void Material(float id, float3 q, float3 m, inout float3 tint, inout float rough, inout float3 coat, inout float metal, inout float grain, inout float3 glow)
{
    rough = 0.9; coat = 0.012; grain = 0.10;
    if (id < 40)
    {
        int i = (int)(id / 10) - 1, part = (uint)(id + 0.5) % 10;
        float3 p = ToCoon(q, i);
        if (part == 0) { tint = Fur(p, i); grain = 0.30; }
        else if (part == 1) { tint = 0.022; rough = 0.45; coat = 0.03; }
        else if (part == 2)
        {
            tint = 0.004; rough = 0.05; coat = 0.05; grain = 0;
            glow = 3.2 * smoothstep(0.955, 0.975, dot(m, normalize(float3(-0.45, 0.55, -0.70)))) + 0.5 * smoothstep(0.96, 0.98, dot(m, normalize(float3(0.35, -0.35, -0.85))));
        }
        else if (part == 3) { tint = 0.010; rough = 0.22; coat = 0.06; grain = 0.02; }
        else if (part == 4)
        {
            float s = i == 0 ? HungTail(q).y * 7.5 : TailAlong(p, i) * 2.6;
            tint = lerp(float3(0.30, 0.28, 0.26), 0.014, smoothstep(0.42, 0.56, frac(s)) * smoothstep(1.0, 0.92, frac(s)));
            grain = 0.30;
        }
        else
        {
            float3 f = p - Held(i);
            rough = 0.5; coat = 0.03; grain = 0.04;
            if (i == 0)
            {
                tint = f.y < -0.092 ? float3(0.50, 0.24, 0.07) : float3(0.80, 0.48, 0.08); // crust, cheese
                float spots = min(min(length(f.xy - float2(-0.035, -0.045)), length(f.xy - float2(0.045, -0.020))), length(f.xy - float2(-0.002, 0.055)));
                if (f.y > -0.092 && f.z < 0) tint = lerp(float3(0.55, 0.035, 0.015), tint, smoothstep(0.022, 0.027, spots));
            }
            else if (i == 1)
            {
                float2 e = f.xy - float2(0, 0.03);
                tint = f.z < -0.004 + 0.012 * sin(atan2(e.y, e.x) * 7) ? float3(0.85, 0.16, 0.36) : float3(0.52, 0.27, 0.09);
                float2 cell = floor(e * 60); // sprinkles
                float pick = Hash2((uint2)(cell + 400), 5);
                if (tint.b > 0.2 && pick > 0.86) tint = pick > 0.95 ? float3(0.9, 0.8, 0.1) : pick > 0.90 ? float3(0.1, 0.6, 0.8) : 0.9;
            }
            else tint = float3(0.66, 0.62, 0.50);
        }
    }
    else if (id < 40.5) { tint = float3(0.50, 0.53, 0.55); rough = 0.34; metal = 1; grain = 0.12; }
    else if (id < 41.5) { tint = 0.010; rough = 0.24; coat = 0.05; grain = 0.10; }
    else if (id < 42.5) { tint = float3(0.60, 0.58, 0.50); rough = 0.8; coat = 0.02; }
    else // tin can: a red label between two bare ends
    {
        float along = q.y > 0.5 ? abs(-0.43 * (q.x + 0.31) + 0.90 * (q.y - 0.76)) : abs(0.80 * (q.x + 0.40) + 0.60 * (q.z + 0.93));
        bool label = along < 0.066;
        tint = label ? along < 0.018 ? float3(0.75, 0.70, 0.55) : float3(0.55, 0.03, 0.02) : 0.6;
        metal = label ? 0 : 1; rough = 0.3; coat = 0.04;
    }
}
static const float3 Mist = float3(0.022, 0.060, 0.054);
float3 Forest(float3 d) // moonlit trees, seen past the clearing
{
    float az = atan2(d.x, d.z), el = d.y;
    float3 c = lerp(float3(0.050, 0.125, 0.115), float3(0.006, 0.016, 0.034), saturate(el * 3.2 + 0.20));
    float moon = acos(clamp(dot(d, normalize(float3(-0.150, 0.082, 1))), -1, 1));
    c += float3(0.55, 0.75, 0.80) * (0.30 * exp(-moon * 13) + 0.10 * exp(-moon * 4));
    if (moon < 0.052) c = float3(2.3, 2.4, 2.1) * (0.72 + 0.5 * CaseTex.SampleLevel(Wrap, float2(az, el) * 2.2, 3).a);
    [unroll] for (int k = 0; k < 4; k++) // four rows of trunks, the nearest last and darkest
    {
        float x = az * (34 - k * 7.5) + k * 5.3 + 60, cell = floor(x), r = Hash2(uint2((uint)cell, k), 41), r2 = Hash2(uint2((uint)cell, k), 42);
        float bend = 0.10 * sin(el * 9 + r * 20), wide = 0.09 + 0.10 * r2 + 0.10 * exp(-(el + 0.10) * 26);
        float trunk = abs(frac(x) - 0.30 - 0.40 * r - bend) - wide;
        float leaves = CaseTex.SampleLevel(Wrap, float2(az * 1.9 + k * 0.37, el * 1.9 + k * 0.21), 2).a;
        float canopy = 0.62 - (el - 0.088 - 0.010 * (3 - k) + 0.05 * abs(sin(az * 7 + 1.4))) * 4.5 - leaves;
        float shade = smoothstep(0.03, -0.02, min(trunk + 0.6 * smoothstep(0.11, 0.05, moon), canopy + 0.5 * smoothstep(0.10, 0.05, moon)));
        c = lerp(c, lerp(float3(0.020, 0.055, 0.050), float3(0.002, 0.006, 0.006), k / 3.0), shade);
    }
    float3 eyes = 0;
    [unroll] for (int e = 0; e < 4; e++) // somebody else is out there
    {
        float2 at = float2(az, el) - float2(e == 0 ? -0.245 : e == 1 ? 0.105 : e == 2 ? 0.205 : -0.085, e == 1 ? -0.012 : 0.004);
        at.x = abs(at.x) - 0.0062;
        eyes += float3(1.6, 1.1, 0.25) * smoothstep(0.0034, 0.0018, length(at)) * step(0.10, frac(Time * 0.21 + e * 0.37));
    }
    return lerp(c, Mist, smoothstep(0.035, -0.085, el)) + eyes;
}
float3 Fireflies(float3 ro, float3 rd, float far)
{
    float3 c = 0;
    [loop] for (int i = 0; i < 9; i++)
    {
        float k = i * 2.399, t = Time * 0.35 + k;
        float3 at = float3(sin(k) * 1.25 + 0.22 * sin(t * 1.7), -0.55 + 0.75 * sin(k * 2.7) + 0.12 * sin(t * 2.3), cos(k) * 1.1 + 0.2 * cos(t)) - ro;
        float along = dot(at, rd);
        if (along < 0 || along > far) continue;
        float off = length(at - rd * along);
        c += float3(1.25, 1.10, 0.22) * (6 * smoothstep(0.012, 0.006, off) + 0.45 * exp(-off * 38)) * (0.35 + 0.65 * saturate(0.5 + sin(t * 4.1 + k)));
    }
    return c;
}
void ForestFloor(float3 p, float4 s, inout float3 tint, inout float rough, inout float3 coat)
{
    tint = lerp(float3(0.016, 0.034, 0.010), float3(0.055, 0.095, 0.022), saturate(s.a * 1.9 - 0.5)) * (0.5 + s.x); // moss
    rough = 0.9; coat = 0.01;
    [unroll] for (int k = 0; k < 2; k++) // fallen leaves
    {
        float2 g = p.xz * (4.6 + k * 1.7) + 50 + k * 7.7, cell = floor(g);
        float a = Hash2((uint2)cell, 71 + k) * 6.283, pick = Hash2((uint2)cell, 73 + k);
        float2 q = frac(g) - 0.5 - 0.22 * float2(sin(a * 3), cos(a * 5));
        q = float2(cos(a) * q.x + sin(a) * q.y, -sin(a) * q.x + cos(a) * q.y);
        float leaf = abs(q.y) - 0.085 * (1 - q.x * q.x / 0.048);
        if (pick > 0.52 && abs(q.x) < 0.22 && leaf < 0)
            tint = (pick > 0.84 ? float3(0.36, 0.045, 0.012) : pick > 0.68 ? float3(0.42, 0.17, 0.020) : float3(0.20, 0.090, 0.028)) * (abs(q.y) < 0.008 ? 0.5 : 0.8 + 0.4 * s.x);
    }
}

// ---------- Louie ----------
// A Doberman in a tuxedo, after a photo of the real one: sitting on a woven rug in the desert between two obelisks,
// a pyramid behind him and a friend looking on.
// Drawn in the printer's place by LouiePS. He pants and grins, and every so often shows his teeth.
static float JawOpen, Snarl, Wink;
static float2 Nod; // head: turn, tilt
void AnimateLouie()
{
    Yaw = sin(Time * 0.33) * 0.26;
    Snarl = smoothstep(0.62, 0.68, frac(Time / 14)) * smoothstep(0.94, 0.88, frac(Time / 14));
    JawOpen = lerp(0.40 + 0.09 * sin(Time * 9), 0.20 + 0.035 * sin(Time * 31), Snarl);
    Nod = lerp(float2(sin(Time * 0.6) * 0.17, sin(Time * 0.9) * 0.13), float2(sin(Time * 23) * 0.012, 0), Snarl);
    Wink = step(0.965, frac(Time * 0.27)) * (1 - Snarl);
}
float3 LouieHead(float3 p) // origin where the head meets the neck
{
    p -= float3(0, 1.215, -0.030);
    float s, c;
    sincos(Nod.x, s, c); p.xz = float2(c * p.x - s * p.z, s * p.x + c * p.z);
    sincos(Nod.y, s, c); p.xy = float2(c * p.x - s * p.y, s * p.x + c * p.y);
    sincos(0.10 - 0.16 * Snarl, s, c); p.yz = float2(c * p.y + s * p.z, -s * p.y + c * p.z); // chin up, or down to growl
    return p;
}
float3 JawSpace(float3 h) // the lower jaw swings on its hinge
{
    h -= float3(0, -0.030, -0.080);
    float s, c; sincos(JawOpen, s, c);
    return float3(h.x, c * h.y - s * h.z, s * h.y + c * h.z);
}
float Teeth(float3 q, float size) // points down; z runs back from the front of the jaw
{
    float along = clamp(q.z / 0.18, 0, 1);
    float3 r = float3(abs(q.x) - lerp(0.030, 0.050, along), q.y, q.z - clamp(round(q.z / 0.025), 1, 7) * 0.025);
    float d = Rod(r, 0, float3(0, -0.022 * size, 0), 0.0100, 0.0025);
    d = min(d, Rod(float3(abs(q.x) - 0.031, q.y, q.z - 0.006), 0, float3(0.002, -0.050 * size, -0.004), 0.0125, 0.0025));    // fangs
    return min(d, Rod(float3(q.x - clamp(round(q.x / 0.0115), -2, 2) * 0.0115, q.y, q.z + 0.008), 0, float3(0, -0.015 * size, 0), 0.0065, 0.004));
}
float Trunk(float3 p) // chest, back and neck: what the jacket is cut from
{
    float d = Rod(p, float3(0, 0.34, 0.26), float3(0, 0.80, 0), 0.235, 0.185);
    d = SMin(d, Ell(p - float3(0, 0.70, -0.055), float3(0.205, 0.27, 0.190)), 0.08);
    return SMin(d, Rod(p, float3(0, 0.86, 0.01), float3(0, 1.17, -0.035), 0.150, 0.098), 0.10);
}
// Materials: 10 coat, 11 lower jaw, 12 eyes, 13 nose, 14 tongue, 15 teeth, 16 jacket and shirt, 17 satin, 20 friend, 21 friend's nose,
// 30 steel, 31 cabinet, 32 counter, 33 wall, 34 rug
float2 Dog(float3 p)
{
    float2 a = float2(1e3, 0);
    float3 m = float3(abs(p.x), p.yz), h = LouieHead(p), mh = float3(abs(h.x), h.yz), j = JawSpace(h);
    float trunk = Trunk(p);
    float fur = SMin(trunk, Ell(m - float3(0.195, 0.235, 0.190), float3(0.150, 0.230, 0.270)), 0.05);              // haunches
    fur = SMin(fur, Rod(m, float3(0.130, 0.60, -0.095), float3(0.125, 0.085, -0.165), 0.076, 0.046), 0.05);        // front legs
    float paw = Ell(m - float3(0.125, 0.045, -0.205), float3(0.062, 0.046, 0.088));
    paw = min(paw, Ell(m - float3(0.262, 0.045, -0.105), float3(0.058, 0.045, 0.135)));
    paw += 0.004 * sin(clamp(m.x - (m.z < -0.13 ? 0.125 : 0.262), -0.06, 0.06) * 150) * smoothstep(-0.14, -0.21, m.z);  // toes
    fur = SMin(fur, paw, 0.03);
    float head = Ell(h - float3(0, 0.070, -0.030), float3(0.108, 0.098, 0.140));
    head = SMin(head, Ell(mh - float3(0.052, 0.022, -0.070), float3(0.062, 0.068, 0.085)), 0.04);                 // cheeks
    float lift = 0.012 * Snarl * smoothstep(-0.18, -0.30, h.z);
    float3 z = h - float3(0, 0.018 + lift, -0.235);
    float muzzle = Ell(z, float3(0.060, 0.046, 0.185));
    muzzle = max(muzzle, -(z.y + 0.032));                                                                         // flat palate
    head = SMin(head, muzzle, 0.035);
    head += 0.0035 * Snarl * sin(h.z * 170 + mh.x * 60) * smoothstep(0.02, 0.05, h.y) * smoothstep(-0.13, -0.20, h.z) * smoothstep(-0.36, -0.31, h.z); // wrinkles
    float3 e = mh - float3(0.072, 0.140, 0.015);
    float up = saturate(e.y / 0.25), ear = length((e - float3(0.034 * up, 0.25 * up, 0.010 * up)) / float3(1, 1, 0.55)) - lerp(0.062, 0.010, up * up);  // cropped ears
    ear = max(ear * 0.55, -(length((e - float3(0.010 + 0.034 * up, 0.25 * up, -0.036)) / float3(0.9, 1, 0.9)) - lerp(0.045, 0.004, up * up)) * 0.6);
    head = SMin(head, ear, 0.025);
    fur = SMin(fur, head, 0.04);
    Add(a, fur, 10);
    Add(a, Ell(j - float3(0, -0.022, -0.120), float3(0.050, 0.024, 0.165)), 11);
    float curl = j.z + 0.20;
    Add(a, Ell(j - float3(0, 0.010 + 0.020 * Snarl * 0 - 1.4 * curl * curl * step(curl, 0), -0.150), float3(0.032, 0.0095, lerp(0.150, 0.095, Snarl))) * 0.75, 14);
    Add(a, Teeth(h - float3(0, -0.010 + lift, -0.372), 1 + 0.35 * Snarl), 15);
    float3 l = j - float3(0, 0.000, -0.262); l.y = -l.y;
    Add(a, Teeth(l, 0.85 + 0.25 * Snarl), 15);
    Add(a, length(mh - float3(0.057, 0.087, -0.139 + 0.030 * Wink)) - 0.0225, 12);
    Add(a, Ell(h - float3(0, 0.038 + lift, -0.412), float3(0.036, 0.029, 0.026)), 13);
    // The tuxedo is a second skin over the trunk
    float hem = p.z < 0 ? 0.52 + 0.10 * saturate(-p.z * 5) - 0.9 * max(0.10 - abs(p.x), 0) : 0.52 - 0.55 * p.z;
    float coat = max(trunk - 0.016 - 0.004 * sin(p.y * 40 + p.x * 9) * smoothstep(0.75, 0.55, p.y), max(hem - p.y, p.y - 1.035));
    Add(a, coat * 0.9, 16);
    Add(a, length(float2(length(p.xz - float2(0, -0.012)) - 0.146, (p.y - 1.030 - 0.10 * p.z) * 0.62)) - 0.017, 16);  // collar
    float3 b = p - float3(0, 0.985, -0.185);
    Add(a, max(RBox(float3(abs(b.x) - 0.052, b.yz), float3(0.045, 0.034, 0.016), 0.008), abs(b.y) - 0.012 - 0.40 * abs(b.x)), 17);   // bow tie
    Add(a, Ell(b - float3(0, 0, -0.006), float3(0.016, 0.016, 0.018)), 17);
    [unroll] for (int k = 0; k < 3; k++) Add(a, length(p - float3(0, 0.885 - k * 0.095, -0.232 - 0.022 * k + 0.010 * k * k)) - 0.0125, 17);
    return a;
}
float2 MapLouie(float3 p)
{
    float2 a = float2(1e3, 0);
    const float tall = 1.12;
    float3 q = (p - float3(-0.04, 0.03, 0)) / tall;
    float ball = length((q - float3(0, 0.82, 0)) * float3(1, 0.55, 1)) - 0.56;
    if (ball > 0.12) Add(a, ball * tall, 0); else { float2 d = Dog(q); Add(a, d.x * tall, d.y); }
    // The friend, mostly out of the picture
    float3 f = p - float3(0.80, 0, -0.98);
    float near = length(f - float3(0.05, 0.36, -0.03)) - 0.62;
    if (near > 0.1) Add(a, near, 0);
    else
    {
        float d = SMin(Ell(f - float3(0.04, 0.40, -0.06), float3(0.135, 0.125, 0.135)), Rod(f, float3(0.02, 0.41, -0.05), float3(-0.20, 0.55, 0.06), 0.105, 0.045), 0.06);
        d = SMin(d, Rod(f, float3(0.07, 0.36, -0.08), float3(0.26, 0.02, -0.20), 0.120, 0.190), 0.08);
        d = SMin(d, min(Ell(f - float3(0.155, 0.47, 0.02), float3(0.055, 0.085, 0.030)), Ell(f - float3(-0.010, 0.47, -0.165), float3(0.050, 0.085, 0.030))), 0.03);
        Add(a, d + 0.002 * sin(f.x * 120) * sin(f.y * 110) * sin(f.z * 115), 20);
        Add(a, Ell(f - float3(-0.235, 0.575, 0.075), float3(0.036, 0.030, 0.034)), 21);
        Add(a, min(length(f - float3(-0.050, 0.515, -0.075)), length(f - float3(0.040, 0.520, 0.050))) - 0.024, 21);
    }
    float3 o = float3(abs(p.x) - 1.16, p.y, p.z - 0.62); // obelisks
    float side = max(abs(o.x), abs(o.z)), wide = 0.185 - 0.030 * p.y;
    Add(a, max(max(side - wide, (side + 0.62 * (p.y - 1.93)) * 0.85) * 0.97, RBox(o, float3(0.4, 4, 0.4), 0)), 30);
    Add(a, RBox(o - float3(0, 0.03, 0), float3(0.25, 0.07, 0.25), 0.012), 31);
    if (p.y > 0.16) Add(a, p.y - 0.06, 0);
    else
    {
        float3 r = p - float3(-0.06, 0.016, -0.10); r.xz = float2(0.985 * r.x + 0.174 * r.z, -0.174 * r.x + 0.985 * r.z);
        float shag = 0.010 * sin(p.x * 71 + 3 * sin(p.z * 43)) * sin(p.z * 67 + 3 * sin(p.x * 39));
        Add(a, (RBox(r, float3(0.72, 0.024, 0.50), 0.02) - shag * 0.35) * 0.7, 34);
    }
    return a;
}
float3 DogCoat(float3 p) // black with rust points
{
    float3 black = float3(0.0105, 0.0095, 0.0095), rust = float3(0.300, 0.105, 0.030);
    float3 h = LouieHead(p);
    float mx = abs(p.x), hx = abs(h.x), t = 0;
    t = max(t, smoothstep(0.36, 0.24, p.y) * smoothstep(-0.02, -0.08, p.z) * smoothstep(0.215, 0.195, mx) * step(p.y, 0.5));            // front legs
    t = max(t, smoothstep(0.115, 0.085, p.y));                                                                                   // feet
        if (h.y > -0.10 && p.y > 1.0)
    {
        t = max(t, smoothstep(0.022, 0.014, length(float2(hx - 0.050, h.y - 0.128))) * step(h.z, -0.06));                          // brows
        t = max(t, smoothstep(0.030, 0.012, h.y + 0.06 * smoothstep(-0.10, -0.02, h.z)) * smoothstep(-0.385, -0.360, h.z) * smoothstep(0.02, -0.03, h.z) * smoothstep(0.022, 0.034, hx)); // muzzle sides
        t = max(t, 0.6 * step(0.17, h.y) * smoothstep(-0.004, -0.014, h.z) * smoothstep(0.030, 0.012, abs(hx - 0.090 - 0.12 * (h.y - 0.17))));      // inside the ears
    }
    return lerp(black, rust, t);
}
float Glyph(float2 p, int k) // carved signs in a -1..1 square; negative inside
{
    float2 a = float2(abs(p.x), p.y);
    if (k == 0) return min(abs(length(p) - 0.62) - 0.10, length(p) - 0.20);                                                    // sun
    if (k == 1) return min(max(abs(length((p - float2(0, 0.42)) * float2(1.35, 1)) - 0.36) - 0.10, 0.02 - p.y), min(RRect(p + float2(0, 0.42), float2(0.10, 0.48), 0.02), RRect(p, float2(0.55, 0.10), 0.02))); // ankh
    if (k == 2) { float w = 0.13 * abs(frac(p.x * 1.6) * 4 - 2) - 0.13; float d = 1; for (int i = -1; i <= 1; i++) d = min(d, abs(p.y - i * 0.5 - w) - 0.075); return max(d * 0.7, a.x - 0.85); } // water
    if (k == 3) return min(max(abs(length(a + float2(0, 0.55) * float2(1, sign(p.y))) - 0.98) - 0.07, a.x - 0.85), min(length(p) - 0.20, max(abs(p.x - 0.35 * p.y - 0.10) - 0.06, max(p.y + 0.40, -0.90 - p.y)))); // eye
    if (k == 4) return min(max(length((p - float2(0.12, 0.25)) * float2(2.2, 1)) - 0.62, -0.02 - p.x), RRect(p + float2(0.02, 0.1), float2(0.07, 0.85), 0.02)); // feather
    if (k == 5) return max(a.x * 0.85 + p.y * 0.55 - 0.42, -0.62 - p.y);                                                        // pyramid
    return min(RRect(p + float2(0, 0.55), float2(0.75, 0.09), 0.02), max(length(p + float2(0, 0.45)) - 0.72, -0.40 - p.y));     // loaf
}
void LouieMaterial(float id, float3 q, float3 m, inout float3 tint, inout float rough, inout float3 coat, inout float metal, inout float grain, inout float3 glow, float4 s)
{
    float3 p = (q - float3(-0.04, 0.03, 0)) / 1.12;
    rough = 0.42; coat = 0.035; grain = 0.10;
    if (id < 10.5)
    {
        tint = DogCoat(p);
        float3 h = LouieHead(p);
        if (h.y > 0.235 && h.y < 0.268) { tint = float3(0.95, 0.60, 0.16); metal = 1; rough = 0.22; grain = 0; } // gold ear cuffs
        if (h.y < 0 && h.z < -0.10 && h.z > -0.40 && m.y < -0.45 && p.y > 1.0) { tint = float3(0.16, 0.030, 0.032); rough = 0.25; } // palate
    }
    else if (id < 11.5) { tint = m.y > 0.25 ? float3(0.17, 0.030, 0.034) : lerp(float3(0.011, 0.010, 0.010), float3(0.25, 0.085, 0.026), smoothstep(0.2, 0.5, abs(m.x))); rough = 0.3; }
    else if (id < 12.5)
    {
        float3 h = LouieHead(p); float iris = length(float2(abs(h.x) - 0.060, h.y - 0.090));
        tint = iris < 0.0095 ? 0.004 : float3(0.085, 0.032, 0.010); rough = 0.05; coat = 0.05; grain = 0;
        glow = 3.0 * smoothstep(0.945, 0.970, dot(m, normalize(float3(-0.40, 0.60, -0.70)))) + Snarl * float3(1.7, 0.10, 0.02) * step(0.0085, iris);
    }
    else if (id < 13.5) { tint = 0.008; rough = 0.22; coat = 0.06; grain = 0.25; }
    else if (id < 14.5) { tint = float3(0.62, 0.150, 0.165) * (0.75 + 0.25 * smoothstep(0, 0.006, abs(p.x))); rough = 0.25; coat = 0.05; }
    else if (id < 15.5) { tint = float3(0.74, 0.70, 0.58); rough = 0.18; coat = 0.05; grain = 0.01; }
    else if (id < 16.5)
    {
        float open = 0.040 + (p.y - 0.60) * 0.40, x = abs(p.x);
        rough = 0.85; coat = 0.02;
        float band = p.y - 0.10 * p.z;
        if (p.y > 1.000 && abs(band - 1.030) < 0.05) // gold, lapis, red and turquoise beads
        {
            float bead = abs(frac(atan2(p.x, -p.z) * 6.5) - 0.5);
            bool gold = abs(band - 1.030) > 0.018 || bead > 0.40;
            tint = gold ? float3(0.95, 0.60, 0.16) : frac(atan2(p.x, -p.z) * 3.25) < 0.5 ? float3(0.015, 0.070, 0.300) : frac(atan2(p.x, -p.z) * 1.625) < 0.5 ? float3(0.42, 0.040, 0.015) : float3(0.020, 0.300, 0.270);
            metal = gold ? 1 : 0; rough = 0.24; coat = 0.05; grain = 0.03;
        }
        else if (p.y > 1.012 || (p.z < 0 && p.y > 0.56 && x < open)) tint = 0.66 - 0.25 * smoothstep(0.0025, 0.0008, abs(x - 0.0)) * step(p.y, 0.95); // shirt
        else if (p.z < 0.02 && x < open + 0.040) { tint = 0.014; rough = 0.25; coat = 0.05; }                    // satin lapels
        else tint = lerp(0.42, 0.013, smoothstep(0.0022, 0.0042, abs(frac((atan2(p.x, -p.z) + 0.25 * p.y) * 7.5) - 0.5) / 7.5 * 0.9)); // pinstripes
    }
    else if (id < 17.5) { tint = 0.010; rough = 0.22; coat = 0.06; }
    else if (id < 20.5) { tint = lerp(float3(0.200, 0.108, 0.048), float3(0.022, 0.014, 0.010), max(0.9 * smoothstep(0.22, 0.10, length(q - float3(0.575, 0.57, -0.905))), 0.8 * smoothstep(0.50, 0.53, q.y - 0.25 * (0.80 - q.x)))) * (0.45 + 1.1 * s.x); rough = 0.8; coat = 0.015; grain = 0.3; }
    else if (id < 21.5) { tint = 0.010; rough = 0.2; coat = 0.06; }
    else if (id < 31.5) // sandstone, with a column of signs down each face
    {
        tint = float3(0.40, 0.235, 0.110) * (0.70 + 0.6 * s.x); rough = 0.9; coat = 0.015; grain = 0.25;
        if (id < 30.5)
        {
            if (q.y > 1.66) { tint = float3(0.95, 0.60, 0.16); metal = 1; rough = 0.28; grain = 0.06; } // gilded tip
            else
            {
                float x = abs(m.x) > abs(m.z) ? q.z - 0.62 : abs(q.x) - 1.16, row = floor(q.y / 0.215);
                float2 c = float2(x / 0.092, frac(q.y / 0.215) * 2.5 - 1.25);
                int k = (int)(Hash2(uint2((uint)(row + 9), (uint)(q.x > 0 ? 1 : 2)), abs(m.x) > abs(m.z) ? 3 : 4) * 6.99);
                float cut = min(Glyph(c, k), abs(abs(c.x) - 1.30) - 0.05);
                if (q.y > 0.12) tint = lerp(tint, k % 3 == 0 ? float3(0.030, 0.100, 0.150) : k % 3 == 1 ? float3(0.150, 0.030, 0.014) : float3(0.055, 0.032, 0.018), 0.90 * smoothstep(0.05, -0.03, cut));
            }
        }
    }
    else // the rug: lapis, gold and red bands around a sand field
    {
        float2 r = q.xz - float2(-0.06, -0.10); r = float2(0.985 * r.x + 0.174 * r.y, -0.174 * r.x + 0.985 * r.y);
        float in_ = min(0.72 - abs(r.x), 0.50 - abs(r.y)), step_ = frac((abs(r.x) / 0.72 > abs(r.y) / 0.50 ? r.y : r.x) * 9);
        tint = in_ < 0.030 ? float3(0.42, 0.22, 0.045) : in_ < 0.105 ? (abs(step_ - 0.5) * 0.15 < in_ - 0.030 ? float3(0.018, 0.060, 0.190) : float3(0.44, 0.24, 0.05)) : in_ < 0.130 ? float3(0.42, 0.22, 0.045) : in_ < 0.165 ? float3(0.28, 0.035, 0.018) : float3(0.36, 0.235, 0.115);
        tint *= 0.6 + 0.8 * s.x; rough = 0.95; coat = 0.01; grain = 0.4;
    }
}
static bool Louie;
static bool Raccoons; // set by the entry points, so each one compiles to just its own scene
float2 Things(float3 p) { return Louie ? MapLouie(p) : Raccoons ? MapRaccoons(p) : Map(p); }
float3 MapNormal(float3 p)
{
    if (Raccoons || Louie) // in a loop, so the big scene is compiled in once instead of four times
    {
        float3 n = 0;
        [loop] for (int i = 0; i < 4; i++)
        {
            float3 e = 0.5773 * (2 * float3((((uint)i + 3) >> 1) & 1, ((uint)i >> 1) & 1, (uint)i & 1) - 1);
            n += e * (Louie ? MapLouie(p + e * 0.0008) : MapRaccoons(p + e * 0.0012)).x;
        }
        return normalize(n);
    }
    const float2 e = float2(1, -1) * 0.0007;
    return normalize(e.xyy * Things(p + e.xyy).x + e.yyx * Things(p + e.yyx).x + e.yxy * Things(p + e.yxy).x + e.xxx * Things(p + e.xxx).x);
}
float3 Turn(float3 v) { float s, c; sincos(Yaw, s, c); return float3(c * v.x - s * v.z, v.y, s * v.x + c * v.z); }
float3 TurnBack(float3 v) { float s, c; sincos(Yaw, s, c); return float3(c * v.x + s * v.z, v.y, -s * v.x + c * v.z); }
static const float3 Middle = float3(0, -1.12, 0.10);  // where the printer stands
float3 ToPrinter(float3 p) { return Turn(p - Middle) - float3(0, 0, 0.25); }

float HitPrinter(float3 ro, float3 rd, out float id)
{
    id = 0;
    ro = ToPrinter(ro); rd = Turn(rd);
    float3 inv = 1 / (abs(rd) < 1e-6 ? 1e-6 : rd), lowest = float3(-0.87, -0.001, -1.60), highest = float3(0.87, 1.24, 0.80);
    if (Raccoons) { lowest = float3(-1.10, -0.001, -1.20); highest = float3(1.12, 1.58, 1.00); }
    if (Louie) { lowest = float3(-3.20, -0.001, -1.40); highest = float3(3.20, 2.60, 1.30); }
    float3 a = (lowest - ro) * inv, b = (highest - ro) * inv, lo = min(a, b), hi = max(a, b);
    float t = max(max(lo.x, max(lo.y, lo.z)), 0), end = min(hi.x, min(hi.y, hi.z));
    if (t >= end) return -1;
    [loop] for (uint i = 0; i < 180 && t < end; i++)
    {
        float2 d = Things(ro + rd * t);
        if (d.x < 0.0005) { id = d.y; return t; }
        t += d.x * (Raccoons || Louie ? 0.85 : 0.92);
    }
    return -1;
}

// ---------- lettering ----------
// 5x7 dot-matrix letters, one row per value: P C L O A D E T R
static const uint Glyphs[63] = {
    30, 17, 17, 30, 16, 16, 16,  14, 17, 16, 16, 16, 17, 14,  16, 16, 16, 16, 16, 16, 31,  14, 17, 17, 17, 17, 17, 14,
    14, 17, 17, 31, 17, 17, 17,  30, 17, 17, 17, 17, 17, 30,  31, 16, 16, 30, 16, 16, 31,  31, 4, 4, 4, 4, 4, 4,
    30, 17, 17, 30, 20, 18, 17 };
static const int Words[14] = { 0, 1, -1, 2, 3, 4, 5, -1, 2, 6, 7, 7, 6, 8 }; // PC LOAD LETTER
/// p in dots: 6 per letter across, 7 down
float Letter(float2 p, int first, int count)
{
    int c = (int)floor(p.x / 6), x = (int)floor(p.x - c * 6.0), y = (int)floor(p.y);
    if (c < 0 || c >= count || x > 4 || y < 0 || y > 6) return 0;
    int g = Words[first + c];
    return g < 0 ? 0 : (Glyphs[g * 7 + y] >> (4 - x)) & 1;
}
float3 PrintedPage(float2 u) // u.x across from the middle, u.y up from the bottom edge
{
    float3 c = 0.62;
    c = lerp(c, 0.02, Letter(float2((u.x + 0.355) / 0.0173, (0.900 - u.y) / 0.0235), 0, 7));
    c = lerp(c, 0.02, Letter(float2((u.x + 0.305) / 0.0173, (0.710 - u.y) / 0.0235), 8, 6));
    // Ink test pattern: overlapping cyan, magenta and yellow
    float2 o = u - float2(0, 0.315);
    if (length(o - float2(0, 0.060)) < 0.105) c *= float3(0.02, 0.75, 1.0);
    if (length(o - float2(-0.062, -0.042)) < 0.105) c *= float3(1.0, 0.03, 0.50);
    if (length(o - float2(0.062, -0.042)) < 0.105) c *= float3(1.0, 0.85, 0.02);
    float bar = (u.x + 0.36) / 0.18;
    if (u.y > 0.035 && u.y < 0.085 && bar >= 0 && bar < 4)
        c = bar < 1 ? float3(0, 0.45, 0.75) : bar < 2 ? float3(0.75, 0.02, 0.30) : bar < 3 ? float3(0.85, 0.65, 0.01) : 0.02;
    return c;
}
void ControlPanel(float2 q, inout float3 tint, inout float rough, inout float3 glow) // on top, to the left of the scanner lid
{
    float2 c = q - float2(-0.640, -0.10);
    if (RRect(c, float2(0.170, 0.42), 0.03) > 0) return;
    tint = float3(0.045, 0.048, 0.052); rough = 0.12;
    float2 l = q - float2(-0.640, -0.385);
    if (RRect(l, float2(0.150, 0.095), 0.01) < 0)
    {
        float2 dots = float2((l.x + 0.150) / 0.0100 + fmod(Time * 10, 114) - 30, (0.062 - l.y) / 0.0178);
        float on = Letter(dots, 0, 14);
        glow = lerp(float3(0.02, 0.10, 0.05), float3(0.55, 2.6, 1.1), on);
        tint = 0.01;
        return;
    }
    float blink = step(0.5, frac(Time * 0.8));
    [unroll] for (int i = 0; i < 3; i++) [unroll] for (int j = 0; j < 2; j++)
    {
        float d = length(q - float2(-0.715 + j * 0.15, -0.17 + i * 0.16));
        float ring = smoothstep(0.006, 0.002, abs(d - 0.040));
        tint = lerp(tint, 0.65, ring);
        if (d < 0.014) glow = i == 0 && j == 0 ? float3(0.5, 2.4, 1.0) : i == 0 ? float3(3.0, 1.3, 0.05) * blink : 0.10;
    }
}
float Box(float3 d, float3 n, float3 u, float2 size)
{
    float k = dot(d, n);
    if (k <= 0.01) return 0;
    float3 p = d / k;
    float2 q = abs(float2(dot(p, u), dot(p, cross(n, u)))) - size;
    return smoothstep(0.05, -0.02, max(q.x, q.y));
}
float3 Studio(float3 d) // dark room: one white key light, white and mint strips
{
    float3 c = lerp(float3(0.006, 0.006, 0.007), float3(0.024, 0.026, 0.028), exp(-6 * abs(d.y - 0.02))) * (Style == 3 ? 0.15 : 1);
    c += Box(d, normalize(float3(-0.75, 0.55, -0.75)), normalize(float3(0.7, 0, -0.7)), float2(0.75, 0.6)) * float3(4.6, 4.8, 5.4);
    c += Box(d, normalize(float3(0.95, 0.30, -0.15)), float3(0, 1, 0), float2(1.2, 0.20)) * float3(5.6, 6.0, 6.8);
    c += Box(d, normalize(float3(-0.95, 0.15, 0.35)), float3(0, 1, 0), float2(1.2, 0.10)) * (Louie ? float3(4.6, 3.6, 2.4) : Style == 3 ? float3(6.0, 1.3, 0.1) : float3(0.8, 6.0, 3.6));
    c += Box(d, float3(0, 1, 0), float3(1, 0, 0), float2(1.2, 0.25)) * float3(2.0, 2.1, 2.3);
    return c;
}
// The two lights that matter most, aimed at directly part of the time: far less grain than hoping to hit them
static const float3 LightN[2] = { normalize(float3(-0.75, 0.55, -0.75)), normalize(float3(0.95, 0.30, -0.15)) };
static const float3 LightU[2] = { normalize(float3(0.7, 0, -0.7)), float3(0, 1, 0) };
static const float2 LightSize[2] = { float2(0.75, 0.6), float2(1.2, 0.20) };
float LightPdf(float3 d, int i)
{
    float k = dot(d, LightN[i]);
    if (k <= 0.01) return 0;
    float3 p = d / k;
    float2 q = abs(float2(dot(p, LightU[i]), dot(p, cross(LightN[i], LightU[i])))) - LightSize[i];
    return max(q.x, q.y) > 0 ? 0 : 1 / (k * k * k * 4 * LightSize[i].x * LightSize[i].y);
}
float3 Scatter(float3 n, inout float3 carry) // a direction for matte surfaces
{
    float pick = Rand();
    float3 d = normalize(n + RandDir() * 0.999);
    if (pick < 0.6)
    {
        int i = pick < 0.35 ? 0 : 1;
        float2 r = float2(Rand(), Rand()) * 2 - 1;
        d = normalize(LightN[i] + LightU[i] * r.x * LightSize[i].x + cross(LightN[i], LightU[i]) * r.y * LightSize[i].y);
    }
    float c = saturate(dot(n, d)) / 3.14159265;
    carry *= c / max(0.4 * c + 0.35 * LightPdf(d, 0) + 0.25 * LightPdf(d, 1), 1e-5);
    return d;
}
float4 Tex(Texture2D t, float2 uv, float dist)
{
    float lod = log2(max(TexSize / Extent * dist * 0.75 / Res, 1));
    return t.SampleLevel(Wrap, uv / Extent, lod);
}


float Pyramid(float3 o, float3 d, float3 at, float turn, float wide, float tall, out float3 n, out float3 hit)
{
    float s, c; sincos(turn, s, c);
    o -= at;
    o.xz = float2(c * o.x + s * o.z, -s * o.x + c * o.z); d.xz = float2(c * d.x + s * d.z, -s * d.x + c * d.z);
    float enter = 0, leave = 1e4; n = 0;
    [unroll] for (int i = 0; i < 4; i++)
    {
        float2 side = i == 0 ? float2(1, 0) : i == 1 ? float2(-1, 0) : i == 2 ? float2(0, 1) : float2(0, -1);
        float3 pn = float3(side.x * tall, wide, side.y * tall);
        float k = dot(pn, d), t = (tall * wide - dot(pn, o)) / (abs(k) < 1e-5 ? 1e-5 : k);
        if (k < 0) { if (t > enter) { enter = t; n = normalize(pn); } } else leave = min(leave, t);
    }
    hit = o + d * enter;
    float3 m = n; n.xz = float2(c * m.x - s * m.z, s * m.x + c * m.z);
    return enter < leave && enter > 0 && hit.y > -0.5 ? enter : -1;
}
float3 Desert(float3 o, float3 d) // what is behind Louie: a sunset and the pyramids, turning with the scene
{
    float up = max(d.y, 0);
    float3 haze = float3(1.05, 0.50, 0.20), sun = normalize(float3(-0.30, 0.085, 1));
    float3 c = lerp(haze, float3(0.17, 0.10, 0.24), smoothstep(0, 0.40, up));
    float close = saturate(dot(d, sun));
    c += float3(1.1, 0.50, 0.14) * pow(close, 60) + float3(0.5, 0.18, 0.05) * pow(close, 9);
    c = lerp(c, float3(6.5, 3.7, 1.3), smoothstep(0.99700, 0.99735, close));
    if (d.y < 0) c = lerp(haze * 0.80, float3(0.50, 0.25, 0.10), smoothstep(0, -0.05, d.y));
    float near = 1e4;
    [unroll] for (int i = 0; i < 3; i++)
    {
        float3 at = i == 0 ? float3(1.2, FloorY, 24) : i == 1 ? float3(-17, FloorY, 38) : float3(20, FloorY, 36), n, hit;
        float t = Pyramid(o, d, at, i == 0 ? 0.62 : i == 1 ? 0.40 : 0.85, i == 0 ? 8.2 : 7.0, i == 0 ? 9.4 : 8.0, n, hit);
        if (t < 0 || t > near) continue;
        near = t;
        float row = floor(hit.y / 0.36), along = (abs(hit.x) > abs(hit.z) ? hit.z : hit.x) / 0.80 + 0.5 * fmod(row, 2);
        float tone = Hash2(uint2((uint)(row + 50), (uint)(floor(along) + 400)), 21 + i);
        float2 edge = float2(frac(along), frac(hit.y / 0.36)); edge = min(edge, 1 - edge) * float2(0.80, 0.36);
        float lit = saturate(dot(n, normalize(float3(-0.85, 0.35, -0.25))));
        float3 stone = float3(0.86, 0.52, 0.25) * (0.80 + 0.32 * tone) * lerp(0.62, 1, smoothstep(0.015, 0.05, min(edge.x, edge.y)));
        stone *= 0.20 + 1.25 * lit;
        c = lerp(stone, haze * 0.75, 1 - exp(-t * (i == 0 ? 0.010 : 0.022)));
    }
    return c;
}
void Sand(float3 q, float4 s, inout float3 tint, inout float rough, inout float3 coat, inout float3 n)
{
    float wave = q.z * 9 + 1.4 * sin(q.x * 1.3 + 0.6 * sin(q.z * 0.8)) + 1.5 * (s.x - 0.5);
    float calm = smoothstep(0.7, 1.6, length(q.xz * float2(0.8, 1)));
    n = normalize(n + TurnBack(float3(0.05 * cos(q.x * 1.3), 0, -0.17 * cos(wave)) * calm));
    tint = float3(0.46, 0.265, 0.115) * (0.72 + 0.45 * s.x) * (0.94 + 0.10 * sin(wave) * calm);
    rough = 0.95; coat = 0.015;
}

float4 Trace(float4 pos)
{
    Rng = (uint)pos.x * 1973u + (uint)pos.y * 9277u + PassNo * 26699u + FrameNo * 81173u;
    Rand();
    float2 uv = (pos.xy + float2(Rand(), Rand()) - Res * 0.5) / Res * float2(1, -1);
    float3 ro = float3(0, 0.95, -4.0), look = float3(0, -0.70, -0.10);
    if (Raccoons) { AnimateRaccoons(); ro = float3(0, 0.18, -4.15); look = float3(0, -0.44, 0); }
    else if (Louie) { AnimateLouie(); ro = float3(0.05, -0.02, -3.75); look = float3(0.05, 0.00, 0); }
    else Animate();
    float3 f = normalize(look - ro), r = normalize(cross(float3(0, 1, 0), f));
    float3 rd = normalize(f * 1.60 + r * uv.x + cross(f, r) * uv.y);
    float3 light = 0, carry = 1;
    float travelled = 0;

    [loop] for (uint bounce = 0; bounce < 6; bounce++)
    {
        float id, t = HitPrinter(ro, rd, id), tf = rd.y < -1e-4 ? (FloorY - ro.y) / rd.y : -1;
        bool printer = t > 0 && (tf < 0 || t < tf);
        bool sky = !printer && (tf < 0 || tf > 14);
        if (Raccoons && bounce < 2) light += carry * Fireflies(ro, rd, sky ? 50 : printer ? t : tf);
        if (sky) { light += carry * (Raccoons ? bounce == 0 ? Forest(rd) : Studio(rd) * float3(0.80, 0.95, 1.0) + float3(0.05, 0.10, 0.10) * smoothstep(-0.1, 0.5, rd.y)
            : Louie ? bounce == 0 ? Desert(ToPrinter(ro), ToPrinter(ro + rd) - ToPrinter(ro)) * float3(0.62, 0.50, 0.50) : Studio(rd) * float3(1.0, 0.82, 0.60) + float3(0.16, 0.13, 0.095) * smoothstep(-0.3, 0.6, rd.y) : Studio(rd)); break; }
        t = printer ? t : tf;
        if (Raccoons && bounce == 0) // night mist: the clearing fades into the trees
        {
            float mist = 1 - exp(-0.050 * max(t - 4.6, 0) * max(t - 4.6, 0));
            light += Mist * mist;
            carry *= 1 - mist;
        }
        if (Louie && bounce == 0 && !printer) // the sand fades into the evening haze
        {
            float far = 1 - exp(-0.018 * max(t - 4, 0) * max(t - 4, 0));
            light += float3(0.52, 0.20, 0.08) * far;
            carry *= 1 - far;
        }
        travelled += t;
        float3 p = ro + rd * t, n, tint, coat = 0.04;
        float rough, metal;
        if (printer)
        {
            float3 q = ToPrinter(p), m = MapNormal(q), w = abs(m), glow = 0;
            float4 tz = Tex(CaseTex, q.xy, travelled), tx = Tex(CaseTex, q.zy + 3, travelled), ty = Tex(CaseTex, q.xz + 5, travelled);
            w /= w.x + w.y + w.z;
            float4 s = tz * w.z + tx * w.x + ty * w.y;
            float grain = 0.05;
            metal = 0;
            if (Louie) LouieMaterial(id, q, m, tint, rough, coat, metal, grain, glow, s);
            else if (Raccoons)
            {
                Material(id, q, m, tint, rough, coat, metal, grain, glow);
                if (grain > 0.25) // hair: thin streaks along the body
                {
                    float hair = Tex(CaseTex, q.yx * 1.6, travelled).x * w.z + Tex(CaseTex, q.yz * 1.6 + 2, travelled).x * w.x + Tex(CaseTex, q.zx * 1.6 + 4, travelled).x * w.y;
                    tint *= saturate(0.10 + 1.8 * hair);
                    tint += (0.03 + tint * 0.5) * pow(saturate(1 + dot(TurnBack(m), rd)), 3); // light caught in the fluff
                }
            }
            else if (id < 1.5) // white case
            {
                tint = float3(0.36, 0.37, 0.385); rough = 0.30;
                if (Style == 2) { tint = float3(0.012, 0.016, 0.013); rough = 0.16; }
                if (Style == 3) { tint = 0.009; rough = 0.16; }
                if (m.y > 0.9 && q.y > 0.60) ControlPanel(q.xz, tint, rough, glow);
                if (Style == 3) { glow = Glow * max(glow.r, max(glow.g, glow.b)); tint *= 0.4; }
            }
            else if (id < 2.5) { tint = 0.03; rough = 0.5; }
            else if (id < 3.5) { tint = Style == 3 ? 0.022 : float3(0.13, 0.135, 0.145); rough = 0.30; }
            else if (id < 6.5)
            {
                tint = id > 5.5 ? 0.52 : PrintedPage(float2(q.x, q.z - (id < 4.5 ? PageEnd : PageOut)));
                rough = 0.7; coat = 0.02; grain = 0.02;
                if (Style >= 2) // black paper, glowing ink
                {
                    glow = id > 5.5 ? 0 : (Style == 2 ? float3(0.05, 1.5, 0.28) : Glow * float3(1.25, 0.8, 1)) * saturate(1 - min(tint.r, min(tint.g, tint.b)) / 0.62);
                    tint = Style == 3 ? 0.008 : 0.02;
                    if (Style == 3) coat = 0.01;
                }
            }
            else if (id > 7.5) { tint = id > 8.5 ? float3(0.50, 0.012, 0.018) : 0.62; rough = 0.8; coat = 0.01; grain = 0.12; }
            else
            {
                float k = (q.x - CarX) / 0.115;
                tint = 0.04; rough = 0.2;
                if (m.z < -0.8 && abs(k) < 0.8 && abs(q.y - 0.185) < 0.030)
                    glow = k < -0.4 ? float3(0, 1.1, 1.8) : k < 0 ? float3(1.8, 0.05, 0.8) : k < 0.4 ? float3(1.9, 1.4, 0.02) : 0.25;
            }
            light += carry * glow;
            tint *= 0.94 + 0.12 * s.x;
            rough += 0.10 * s.w;
            n = TurnBack(normalize(m + float3(s.yz - 0.5, s.y - 0.5) * grain));
        }
        else
        {
            float4 s = Tex(FloorTex, p.xz, travelled) * 0.6 + Tex(FloorTex, p.zx * 3.7 + 1.3, travelled * 3.7) * 0.4;
            n = normalize(float3((s.y - 0.5) * 0.05, 1, (s.z - 0.5) * 0.05));
            tint = float3(0.014, 0.015, 0.016) * (0.4 + 1.2 * s.x);
            // Glowing grid, fading into the distance
            float2 g = abs(frac(p.xz * 1.6 + float2(0, Time * 0.12)) - 0.5);
            float gd = 0.5 - max(g.x, g.y);
            if (!Raccoons && !Louie) light += carry * Glow * (exp(-gd * 90) * 0.9 + exp(-gd * 14) * 0.035) * exp(-0.16 * dot(p.xz, p.xz));
            if (Style == 3) tint *= 0.4;
            rough = 0.06 + 0.22 * s.w;
            metal = 0;
            if (Louie) Sand(ToPrinter(p), s, tint, rough, coat, n);
            else if (Raccoons) ForestFloor(p, s, tint, rough, coat);
            else if (Style == 1) { tint = float3(0.13, 0.155, 0.20) * (0.75 + 0.5 * s.x); rough = 0.7; coat = 0.02; } // snow
        }
        if (dot(n, rd) > 0) n = normalize(n - 1.02 * dot(n, rd) * rd);
        float3 f0 = lerp(coat, tint, metal);
        float3 fres = f0 + (1 - f0) * pow(saturate(1 + dot(n, rd)), 5);
        float ps = clamp(dot(fres, 0.3333), 0.15, 0.95);
        if (Rand() < ps) { rd = normalize(reflect(rd, n) + RandDir() * rough * rough * 1.6); carry *= fres / ps; }
        else { carry *= tint * (1 - metal) * (1 - fres) / (1 - ps); rd = Scatter(n, carry); }
        if (dot(rd, n) <= 0) rd = normalize(rd - 1.02 * dot(rd, n) * n);
        ro = p + n * 0.002;
        if (max(carry.x, max(carry.y, carry.z)) < 0.004) break;
    }
    return float4(min(light, 12) * Weight, Weight);
}

float4 ScenePS(float4 pos : SV_Position) : SV_Target { Raccoons = Louie = false; return Trace(pos); }
float4 RaccoonPS(float4 pos : SV_Position) : SV_Target { Raccoons = true; Louie = false; return Trace(pos); }
float4 LouiePS(float4 pos : SV_Position) : SV_Target { Raccoons = false; Louie = true; return Trace(pos); }

Texture2D Hdr : register(t0);
float4 PresentPS(float4 pos : SV_Position) : SV_Target
{
    float3 c = Hdr.SampleLevel(Wrap, pos.xy / Res, max(Pad, 0)).rgb * 1.15;
    c = saturate(c * (2.51 * c + 0.03) / (c * (2.43 * c + 0.59) + 0.14));
    return float4(pow(c, 1 / 2.2), 1);
}

// ---------- the test picture ----------
// Made of whole numbers only, small enough that no graphics chip may round them, so every point has one right answer.
// TestPicture.cs works out the same picture on the processor. Change both together.
Texture2D Known : register(t0);
float4 CheckPS(float4 pos : SV_Position) : SV_Target
{
    uint2 at = (uint2)pos.xy;
    uint h = at.x * 374761393u + at.y * 668265263u + 1u;
    float3 f = float3(at.x, at.y, 7);
    [loop] for (uint i = 0; i < 256; i++)
    {
        h = (h ^ (h >> 15)) * 2246822519u + i;
        uint4 t = (uint4)(Known.Load(int3(h & 511u, (h >> 9) & 511u, 0)) * 255 + 0.5);
        f = f.yzx * 4093 + f + float3(t.xyz);
        f -= 4096 * floor(f * (1.0 / 4096));
        h ^= ((uint)f.x << 20) ^ ((uint)f.y << 10) ^ (uint)f.z ^ (t.w << 5);
    }
    return float4(h & 255u, (h >> 8) & 255u, (h >> 16) & 255u, h >> 24) / 255.0;
}
