#ifndef GIC_BUILDING_PAPERDOLL_INCLUDED
#define GIC_BUILDING_PAPERDOLL_INCLUDED

float4 _BuildingSurface; // x=施工露出高度，y=施工开关，z=损伤，w=修复脉冲。
float4 _BuildingCornerMask;
float _BuildingCornerSize;
float _BuildingFragmentMode;

float BuildingChipDistance(float2 uv)
{
    float4 d = float4(uv.x + 1.0 - uv.y, 2.0 - uv.x - uv.y, 1.0 - uv.x + uv.y, uv.x + uv.y);
    d -= _BuildingCornerSize * _BuildingCornerMask;
    // 未损坏的角也要放行画布外预留的一圈纸边。
    d += 2.0 * (1.0 - step(0.0001, _BuildingCornerMask));
    return min(min(d.x, d.y), min(d.z, d.w));
}

void BuildingClip(float2 uv)
{
    [branch] if (_BuildingSurface.y > 0.5) clip(_BuildingSurface.x - uv.y);
    [branch] if (any(_BuildingCornerMask > 0.0)) clip(BuildingChipDistance(uv));
}

half BuildingNeighborMask(float2 uv)
{
    half cover = 1.0;
    [branch] if (_BuildingSurface.y > 0.5) cover *= step(uv.y, _BuildingSurface.x);
    [branch] if (any(_BuildingCornerMask > 0.0)) cover *= step(0.0, BuildingChipDistance(uv));
    return cover;
}

void BuildingFinishSurface(inout half3 color, float2 uv, half shape)
{
    if (shape < 0.01 || _BuildingFragmentMode > 0.5) return;
    [branch] if (_BuildingSurface.z > 0.0 || _BuildingSurface.w > 0.0)
    {
        // 两道不规则裂纹从受损边缘向主体生长，留出亮的断面，不把整张立牌染黑。
        float y = 1.0 - uv.y;
        float x = uv.x - 0.23 - 0.32 * y;
        x += 0.049 * abs(frac(y * 4.3 + 0.16) - 0.5) + 0.034 * abs(frac(y * 9.7) - 0.5);
        float reach = smoothstep(y - 0.08, y + 0.08, 0.08 + _BuildingSurface.z * 0.95);
        float main = reach * (1.0 - smoothstep(0.004, 0.017, abs(x)));
        float branch = smoothstep(0.19, 0.25, y) * (1.0 - smoothstep(0.45, 0.65, y));
        branch *= 1.0 - smoothstep(0.003, 0.013, abs(x - (y - 0.24) * 0.72));
        float seam = max(main, branch * smoothstep(0.32, 0.72, _BuildingSurface.z));
        color *= 1.0 - _BuildingSurface.z * 0.18 - seam * 0.52 * smoothstep(0.03, 0.30, _BuildingSurface.z);
        color += half3(0.42, 0.29, 0.16) * (1.0 - smoothstep(0.004, 0.012, abs(x - 0.016))) * reach * _BuildingSurface.z;
        color += half3(0.29, 0.87, 0.53) * _BuildingSurface.w * (0.16 + seam * 0.76);
    }
}

#endif
