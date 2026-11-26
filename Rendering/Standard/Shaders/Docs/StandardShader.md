Foundations

- Radiance: Light energy tracelling along one ray, the quantity every term in the shader computes
- BRDF: For a given incoming light direction and outgoing view direction, how much light the surface feflects
- Rendering/reflectance equation: Outgoing light = sum over incoming directions of incoming light x BRDF x N*L
- Energy conversation: A surface can't reflect more light than it receives
- Microfacet theory: A rough surface is modelled as many tiny mirrors, and roughness is how spread out their orientations are
- Linear vs sRGB: Lighting math happens in linear space, and color textures are decoded from sRGB first

Material model (metallic/roughness workflow)

- Albedo/base color: The surfaces color with all lighting removed
- Metallic:
    - Metals have no diffuse, and their specular is tinted by the albedo
    - Dieletrics have a fixed, uncolored specular
- F0 (reflectance looking straight at the surface): 0.04 for dieletrics, the albedo for metals.
- ORM: AO, roughness, and metallic stored in R, G, B channels of one texture

Normal mapping

- Tangent space and the TBN matrix: tangent space is the per-texel frame the normal map is authored in. The TBN matrix (tangent, bitangent, normal) rotates it into world space
- Bitangent sign: handles mirrored UVs
- Detailed normals with RNM blending (reoriented normal mapping): combines two normal maps without flattening either one

Direct lighting: Cook-Torrance specular BRDF

- GGX / Trowbridge-Reitz distribution: How many microfacets face the half vector H, which sets the highlights shape and tail
- Height-correlated Smith masking-shadowing: Microfacets blocking each other from the light of the camera. The shader stores it as a visibility term
- Schlick Fresnel: Reflectance rises toward grazing angles
- Lambert diffuse: Lambert not Burley/Disney --> look into this

Indirect lighting / image-based lighting

- Diffuse irradiance from spherical harmonics: Ambient probe
- Perfiltered enrionment map: Cubemap mips are blurred by GGX lobes
- Split-sum approximation: Splits the lighting integral into prefiltered radiance x a DFG term
- Karis analytic DFG fit: Compute the term with a fitted formula where most engines sample a LUT. --> Look into this

Energy compensation

- Single-scatter energy loss: GGX models only one bounce, so rough surfaces come out too dark
- Multi-scattering compensation (Turquin/Filament): Rescales specular lobe using DFG term
- Diffuse/specular energy balance: Light reflected by specular never enters the surface to come back out as diffuse

Occlusion

- Baked AO from ORM texture
- SSAO on indirect light only
- Specular occlusion (Lagarde/Frostbite): AO reshaped by view angled and lobe width, since reflections are directional and plain AO doesnt fit them
- Horizon occlusin (Russell / Marmoset): A normal map can bend the reflection vector below the actual surface, and this fades those reflections out. Uses the geometric normal becaue the normal mapped normal causes problems

Aliasing

- Specular aliasing: Highlights flicker when the normal changes faster than one pixel can sample
- Geometric specular AA (Kaplanyan-Tokuyoshi): measures how much the normal varies across a pixel and widens the GGX lobe to match
- Pixel quads and ddx/ddy: GPU runs pixels in 2x2 groups, which is how a shader gets SS derivatives

------------------

Lambertian reflectance

- Property that defines an ideal matte or diffusely reflecting surface
- Reflectance is calculated by taking the dot product of the surfaces unit normal vector and a normalized light-direction vector pointing from the surface to the light source, this number is then multiplied by the color of the surface and the intensity of the light hitting the surface

Indirect Lighting

- specular = D · G · F / (4 · N·L · N·V)
- D: Distribution, how many microfacets face H, size and shape of the highlight
- G: Geometry (masking-shadowing): Of those how many can both the light and the camera see? - Darkens grazing angles
- F: Fresnel - How much does each of those mirrors reflect, reflections getting stronger toward the edges

- Normal distribution function is a stastical description of the surface, the density of microfacet normals pointing in each direction
- A smooth surface has almost all its facets pointing along N, so D is a tall narrow spike around N, a rough surface spreads its facets out, so D is low and wide
