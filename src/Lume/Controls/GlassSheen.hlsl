// fxc /T ps_2_0 /E main /Fo Controls/GlassSheen.ps Controls/GlassSheen.hlsl
sampler2D input : register(s0);
float2 size : register(c0);
float2 shape : register(c1); // live radius, direction
float2 phase : register(c2); // progress, glass brightness

float gain : register(c3);
float4 main(float2 uv : TEXCOORD) : COLOR
{
    // Distance inside the actual glass clip, in layout units.
    float2 q=abs((uv-.5)*size)-size*.5+shape.x;
    float d=shape.x-length(max(q,0))-min(max(q.x,q.y),0);
    float x=(uv.x-.5)*shape.y+.5;
    float delta=(x+.065*(uv.y-.5))-(phase.x*1.34-.17);
    float sweep=saturate(1-abs(delta)*3.45);
    sweep=sweep*sweep*(3-2*sweep);
    float rim=saturate(1-abs(d-1.3)*.86);
    float soft=saturate(1-d/8);
    float reflection=(.55*rim+.16*soft*soft)*sweep*(1-.42*uv.y);
    // A narrow neutral falloff keeps the reflection visible on pale surfaces.
    float falloff=saturate(1-abs(d-3.1)*.31);
    float shade=.15*phase.y*falloff*falloff*sweep;
    reflection=saturate(reflection*gain);
    float alpha=reflection+shade*gain*(1-reflection);
    return float4(reflection.xxx,alpha)*tex2D(input,uv).a;
}
