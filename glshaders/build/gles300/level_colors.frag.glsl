#version 300 es
precision mediump float;
#line 1 0
// Colors a rendered level the way that the level shader of the game does.
// Dynamic lighting such as cloud shadows is not included.
precision highp float;

in vec2 v_texcoord0;
in vec4 v_color0;

uniform vec4 u_color;

// The render, with its first row of pixels (which contains decal colors) appended to the bottom.
uniform sampler2D u_texture0;

// The first 8 rows of the palette image.
uniform sampler2D u_levelPaletteTex;

out vec4 fragColor;

vec3 getPalette(float x, float y)
{
    return texture(u_levelPaletteTex, vec2((x + 0.5) / 32.0, (y + 0.5) / 8.0)).rgb;
}

vec3 getDecalColor(float index)
{
    vec2 size = vec2(textureSize(u_texture0, 0));
    return texture(u_texture0, vec2((index + 0.5) / size.x, 1.0 - 0.5 / size.y)).rgb;
}

void main()
{
    vec3 code = floor(texture(u_texture0, v_texcoord0).rgb * 255.0 + 0.5);

    // white is the sky
    if (code.r == 255.0 && code.g == 255.0 && code.b == 255.0)
    {
        fragColor = vec4(getPalette(0.0, 0.0), 1.0) * v_color0 * u_color;
        return;
    }

    float red = code.r;
    float green = code.g;

    float notFloorDark = 1.0;
    if (green >= 16.0)
    {
        notFloorDark = 0.0;
        green -= 16.0;
    }

    bool isDecal = green >= 8.0;
    if (isDecal) green -= 8.0;

    float shadow = 1.0;
    if (red > 90.0)
    {
        shadow = 0.0;
        red -= 90.0;
    }

    // 0 = shaded, 1 = neutral, 2 = lit
    red = max(red - 1.0, 0.0);
    float shade = min(floor(red / 30.0), 2.0);
    float depth = mod(red, 30.0);

    vec3 color = mix(
        getPalette(depth * notFloorDark, 4.0 - shade),
        getPalette(depth * notFloorDark, 7.0 - shade),
        shadow
    );

    if (isDecal)
    {
        vec3 decal = getDecalColor(255.0 - code.b);
        if (shade == 2.0) decal = mix(decal, vec3(1.0), 0.2 - shadow * 0.1);
        decal = mix(decal, getPalette(1.0, 0.0), depth / 60.0);

        float a = mix(0.9, 0.3 + 0.4 * shadow, clamp((depth - 3.5) * 0.3, 0.0, 1.0));
        color = mix(mix(color, decal, 0.7), color * decal * 1.5, a);
    }
    else if (green == 1.0 || green == 2.0)
    {
        // effect colors
        vec3 near = mix(getPalette(30.0, green * 2.0), getPalette(31.0, green * 2.0), shadow);
        vec3 far = mix(getPalette(30.0, green * 2.0 + 1.0), getPalette(31.0, green * 2.0 + 1.0), shadow);
        color = mix(color, mix(near, far, depth / 30.0), code.b / 255.0);
    }

    float fogAmount = 1.0 - getPalette(9.0, 0.0).r;
    float fogDepth = depth < 10.0 ? depth * mix(0.5, 1.0, notFloorDark) : depth;
    color = mix(color, getPalette(1.0, 0.0), clamp(fogDepth * fogAmount / 30.0, 0.0, 1.0));

    fragColor = vec4(color, 1.0) * v_color0 * u_color;
}
