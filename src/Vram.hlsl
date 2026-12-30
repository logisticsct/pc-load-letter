// The video memory test: fills a block of video memory with a pattern, or reads it back and counts what is wrong.
// Compiled ahead of time into Shaders/VramFillCS.cso and VramCheckCS.cso. mac/VramWorker.cs has the same in WGSL; change both together.
cbuffer Job : register(b0) { uint Pattern, Round, Block, None; };
RWByteAddressBuffer Memory : register(u0);
RWByteAddressBuffer Found : register(u1); // how many words are wrong, then the first one: where it is, what was written, what came back

uint4 Want(uint at)
{
    uint4 n = uint4(at, at + 1, at + 2, at + 3) + Block * 0x9E3779B9u;
    if (Pattern == 0) return 0;
    if (Pattern == 1) return 0xFFFFFFFFu;
    if (Pattern == 2) return 0x55555555u;
    if (Pattern == 3) return 0xAAAAAAAAu;
    if (Pattern == 4) return n; // every word holds its own address
    n = (n ^ (n >> 16) ^ (Round * 0x85EBCA6Bu)) * 0x7FEB352Du;
    n = (n ^ (n >> 15)) * 0x846CA68Bu;
    return n ^ (n >> 16);
}

[numthreads(256, 1, 1)] void VramFillCS(uint3 g : SV_GroupID, uint i : SV_GroupIndex)
{
    uint at = ((g.y * 256 + g.x) * 256 + i) * 4;
    Memory.Store4(at * 4, Want(at));
}

[numthreads(256, 1, 1)] void VramCheckCS(uint3 g : SV_GroupID, uint i : SV_GroupIndex)
{
    uint at = ((g.y * 256 + g.x) * 256 + i) * 4;
    uint4 want = Want(at), got = Memory.Load4(at * 4);
    if (all(got == want)) return;
    uint k = got.x != want.x ? 0 : got.y != want.y ? 1 : got.z != want.z ? 2 : 3, before;
    Found.InterlockedAdd(0, (uint)(got.x != want.x) + (uint)(got.y != want.y) + (uint)(got.z != want.z) + (uint)(got.w != want.w), before);
    if (before == 0) Found.Store3(4, uint3(at + k, want[k], got[k]));
}
