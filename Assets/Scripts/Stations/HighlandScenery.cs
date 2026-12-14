using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using static ConductorChaos.Stations.HighlandRoute;

namespace ConductorChaos.Stations
{
    internal sealed class HighlandScenery
    {
        const int Iron=0x34335B, Wood=0x7D493C, Sand=0xEFBF86, Cream=0xF9DA7C, Snow=0xDFE6F3;
        const int Red=0xC34539, Gold=0xF6BC33, Stone=0x777696, Moss=0x7A9B3C, Pine=0x285A51;
        static readonly Vector3 Up = Vector3.up;
        readonly Transform root;
        readonly List<Mesh> owned = new();
        readonly List<Vector3> vertices = new();
        readonly List<Color32> colors = new();
        readonly List<int> indices = new();
        readonly List<Vector3> terrainNormals = new();
        readonly Material material;
        readonly Material terrainMaterial;
        readonly Material waterMaterial;
        readonly Camera skyCamera;
        readonly CameraClearFlags previousClear;
        readonly Skybox sky;
        readonly Material previousSky;
        readonly bool addedSky;
        readonly System.Random random = new(283);
        readonly bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
        readonly Vector3 sun = new Vector3(.43f,.85f,-.35f).normalized;
        Transform station;
        readonly HighlandProps props = Resources.Load<HighlandProps>("HighlandProps");

        internal HighlandScenery(Transform parent)
        {
            root = parent;
            if (props) props.Prepare(owned);
            material = new Material(Resources.Load<Shader>("Highland"));
            skyCamera = Camera.main;
            if (props && props.sky && skyCamera)
            {
                previousClear = skyCamera.clearFlags;
                sky = skyCamera.GetComponent<Skybox>();
                addedSky = !sky;
                if (addedSky) sky = skyCamera.gameObject.AddComponent<Skybox>();
                previousSky = sky.material;
                sky.material = props.sky;
                skyCamera.clearFlags = CameraClearFlags.Skybox;
            }
            var terrainShader = Resources.Load<Shader>("HighlandTerrain");
            if (props && props.terrainStyle && terrainShader)
            {
                terrainMaterial = new Material(props.terrainStyle) { shader = terrainShader, name = "Bergland terrein" };
                SetLayer("_Splat0", props.grass);
                SetLayer("_Splat1", props.rock);
                SetLayer("_Splat2", props.drySand);
                SetLayer("_Splat3", props.snow);
                SetLayer("_DryRock", props.dryRock);
            }

            if (props && props.waterSurface)
            {
                // Keep the campaign preset intact. Open water needs a less saturated horizon
                // and broader shallow colour than the small ponds in the campaign.
                waterMaterial = new Material(props.waterSurface) { name = "Bergland water" };
                waterMaterial.SetColor("_DeepColor", new Color(.155f, .55f, .65f, .96f));
                waterMaterial.SetColor("_ShallowColor", new Color(.35f, .72f, .65f, .62f));
                waterMaterial.SetColor("_HorizonColor", new Color(.62f, .79f, .83f, 1));
                waterMaterial.SetFloat("_DepthDistance", 6f);
                waterMaterial.SetFloat("_MeshDepth", 1f);
                waterMaterial.SetFloat("_FoamWidth", .24f);
                waterMaterial.SetFloat("_GlintAmount", .42f);
                waterMaterial.SetFloat("_StreakScale", 5f);
                waterMaterial.SetFloat("_StreakAmount", .29f);
                waterMaterial.SetFloat("_ReceiveShadowsF", .78f);
                if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset pipeline &&
                    (!pipeline.supportsCameraDepthTexture || !pipeline.supportsCameraOpaqueTexture))
                    waterMaterial.SetFloat("_SceneTextures", 0);
            }

            void SetLayer(string property, TerrainLayer layer)
            {
                if (!layer) return;
                terrainMaterial.SetTexture(property, layer.diffuseTexture);
                terrainMaterial.SetTextureScale(property, new Vector2(1f / layer.tileSize.x, 1f / layer.tileSize.y));
            }
        }

        internal void Dispose()
        {
            if (sky && skyCamera && props && sky.material == props.sky)
            {
                skyCamera.clearFlags = previousClear;
                if (addedSky) Object.Destroy(sky);
                else sky.material = previousSky;
            }
            foreach (var mesh in owned) Object.Destroy(mesh);
            Object.Destroy(material);
            if (terrainMaterial) Object.Destroy(terrainMaterial);
            if (waterMaterial) Object.Destroy(waterMaterial);
        }

        void Face(Vector3 a,Vector3 b,Vector3 c,int tint)
        {
            var normal = Vector3.Cross(b-a,c-a).normalized;
            if (normal.y<0) normal = -normal;
            float light = .61f+.49f*Mathf.Max(0,Vector3.Dot(normal,sun));
            Color color = new Color32((byte)(tint>>16),(byte)(tint>>8),(byte)tint,255);
            color *= new Color(light,light,light*.87f+.13f);
            Color32 shaded = linear ? color.linear : color;
            for (int i=0; i<3; i++)
            {
                indices.Add(vertices.Count);
                vertices.Add(i==0 ? a : i==1 ? b : c);
                colors.Add(shaded);
            }
        }
        void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,int tint)
        {
            Face(a,b,c,tint);
            Face(a,c,d,tint);
        }

        // Separate batches keep the distant valleys out of the camera frustum and
        // keep trees, sleepers and decorative trim out of collision queries.
        void Flush(string name, bool solid=false, Material surface=null, Transform parent=null)
        {
            if (vertices.Count==0) return;
            var mesh = new Mesh { name=name, indexFormat=vertices.Count>65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            owned.Add(mesh);
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            if (terrainNormals.Count > 0) mesh.SetNormals(terrainNormals);
            mesh.SetTriangles(indices,0);
            if (terrainNormals.Count == 0 && !surface) mesh.RecalculateNormals();
            var part = new GameObject(name);
            part.transform.SetParent(parent ? parent : root,false);
            part.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=surface ? surface : material;
            renderer.shadowCastingMode=surface && surface==waterMaterial ? ShadowCastingMode.Off :
                surface ? ShadowCastingMode.On : ShadowCastingMode.TwoSided;
            if (solid) part.AddComponent<MeshCollider>().sharedMesh=mesh;
            vertices.Clear();
            indices.Clear();
            terrainNormals.Clear();
            colors.Clear();
        }
        void Beam(Vector3 a,Vector3 b,float width,float height,int tint)
        {
            Vector3 axis=(b-a).normalized;
            Vector3 side = Mathf.Abs(axis.y)>.999f ? Vector3.right : Vector3.Cross(Up,axis).normalized;
            Vector3 u=side*(width*.5f), v=Vector3.Cross(axis,side)*(height*.5f);
            Quad(a-u+v,b-u+v,b+u+v,a+u+v,tint);
            Quad(a-u-v,a+u-v,b+u-v,b-u-v,tint);
            Quad(a+u-v,a+u+v,b+u+v,b+u-v,tint);
            Quad(a-u-v,b-u-v,b-u+v,a-u+v,tint);
            Quad(a-u-v,a-u+v,a+u+v,a+u-v,tint);
            Quad(b-u-v,b+u-v,b+u+v,b-u+v,tint);
        }

        // Track-kit rail section (across, up) relative to the rail head; foot flares out of the tie plate.
        static readonly Vector2[] RailProfile = {
            new(-.065f,-.16f), new(.065f,-.16f), new(.047f,-.09f), new(.047f,-.057f), new(.078f,-.048f), new(.078f,-.02f),
            new(.059f,0), new(-.059f,0), new(-.078f,-.02f), new(-.078f,-.048f), new(-.047f,-.057f), new(-.047f,-.09f)
        };

        void Rail(Vector3 a,Vector3 b,Vector3 sideA,Vector3 sideB)
        {
            for (int k=0;k<RailProfile.Length;k++)
            {
                Vector2 p=RailProfile[k], q=RailProfile[(k+1)%RailProfile.Length];
                int tint = p.y>-.005f && q.y>-.005f ? 0xB5AAAC : p.y>-.05f && q.y>-.05f ? 0x958E9C : 0x7B7582;
                Quad(a+sideA*p.x+Up*p.y,b+sideB*p.x+Up*p.y,b+sideB*q.x+Up*q.y,a+sideA*q.x+Up*q.y,tint);
            }
        }

        // Box from a to b with chamfered edges all round, so sleepers read as the kit's soft timber.
        void Sleeper(Vector3 a,Vector3 b,float width,float height,float bevel,int tint)
        {
            Vector3 axis=(b-a).normalized;
            Vector3 side=Vector3.Cross(Up,axis).normalized, up=Vector3.Cross(axis,side);
            float w=width*.5f, h=height*.5f, c=bevel;
            Vector3[] Ring(Vector3 o,float inset)
            {
                float x=w-inset, y=h-inset, d=c;
                return new[] { o+side*(x-d)+up*y, o+side*x+up*(y-d), o+side*x-up*(y-d), o+side*(x-d)-up*y,
                               o-side*(x-d)-up*y, o-side*x-up*(y-d), o-side*x+up*(y-d), o-side*(x-d)+up*y };
            }
            var rings=new[] { Ring(a,c*.6f), Ring(a+axis*c,0), Ring(b-axis*c,0), Ring(b,c*.6f) };
            for (int r=0;r<3;r++)
                for (int k=0;k<8;k++)
                    Quad(rings[r][k],rings[r+1][k],rings[r+1][(k+1)%8],rings[r][(k+1)%8],tint);
            for (int k=1;k<7;k++)
            {
                Face(rings[0][0],rings[0][k],rings[0][k+1],tint);
                Face(rings[3][0],rings[3][k+1],rings[3][k],tint);
            }
        }

        void Cone(Vector3 foot,float radius,float height,int color,int sides=6)
        {
            for (int i=0; i<sides; i++)
            {
                float t=2*Mathf.PI/sides;
                Vector3 Edge(int j) => foot + new Vector3(Mathf.Cos(t*j),0,Mathf.Sin(t*j))*radius;
                Face(Edge(i),foot+Up*height,Edge(i+1),color);
            }
        }

        internal void Build()
        {
            var terrain = Terrain();
            for (int line=0; line<Lines.Length; line++)
            {
                var path=Lines[line];
                for (int start=0; start<path.Length-1; start+=Samples)
                    Span(line,path,start,terrain);
            }
        }

        const int Grid=4, Half=320, Size=2*Half+1;
        const int LakeX=320, LakeZ=240, LakeHalfDepth=208, WaterLevel=82;
        static float BankDistance(float x,float z)
        {
            float side = Mathf.Abs(x) / (LakeX - 18f);
            float end = Mathf.Abs(z - LakeZ) / (LakeHalfDepth - 18f);
            float outline = Mathf.Sqrt(Mathf.Sqrt(side*side*side*side + end*end*end*end));
            float bays = 7f*Mathf.Sin(z*.033f+x*.012f) + 4f*Mathf.Sin(x*.044f-z*.037f);
            return (1f-outline)*180f + bays;
        }

        struct Ground
        {
            internal float distance, rail, gap, side, portal, platform, shade;
            internal bool station, tunnel, clearing;
        }

        // Stamp rail heights on a shared grid. The ledge follows the grade even in bends.
        static Ground[,] Heights()
        {
            var cells = new Ground[Size,Size];
            for (int x=0;x<Size;x++)
                for (int z=0;z<Size;z++) cells[x,z].distance=90;
            for (int l=0;l<Lines.Length;l++)
            {
                var path=Lines[l];
                float[] gaps=new float[path.Length];
                for (int i=1;i<path.Length;i++)
                    if (Bridge(l,(float)i/Samples)) gaps[i]=Mathf.Min(1,gaps[i-1]+.09f);
                for (int i=path.Length-2;i>=0;i--)
                    gaps[i]=Mathf.Min(gaps[i],gaps[i+1]+.09f);
                for (int i=0;i<path.Length;i++)
                {
                    Vector3 p=path[i];
                    int cx=Half+Mathf.RoundToInt(p.x/Grid), cz=Half+Mathf.RoundToInt(p.z/Grid);
                    Vector3 right=Vector3.Cross(Up,path[Mathf.Min(path.Length-1,i+1)]-path[Mathf.Max(0,i-1)]).normalized;
                    float platform=0;
                    foreach (var stop in Stops)
                    {
                        if (stop.line!=l) continue;
                        float delta=Mathf.Abs(stop.knot*Samples-i);
                        if (l==0) delta=Mathf.Min(delta,path.Length-1-delta);
                        platform=Mathf.Max(platform,Mathf.SmoothStep(0,1,(34-delta)/19));
                    }
                    float portal=0;
                    for (int j=-18;j<=18;j++)
                        if (Tunnel(l,(float)(i+j)/Samples)) portal=Mathf.Max(portal,1-Mathf.Abs(j)/19f);
                    for (int x=cx-22;x<=cx+22;x++)
                    for (int z=cz-22;z<=cz+22;z++)
                    {
                        ref Ground cell=ref cells[x,z];
                        float dx=(x-Half)*Grid-p.x, dz=(z-Half)*Grid-p.z;
                        float d=dx*dx+dz*dz;
                        if (d>=cell.distance*cell.distance) continue;
                        cell.distance=Mathf.Sqrt(d);
                        cell.rail=p.y;
                        cell.gap=gaps[i];
                        cell.platform=platform;
                        cell.station=platform>.5f;
                        cell.side=dx*right.x+dz*right.z;
                        cell.portal=portal;
                        cell.tunnel=Tunnel(l,(float)i/Samples);
                    }
                }
            }
            return cells;
        }

        static float Elevation(int x,int z,Ground cell)
        {
            float wave = 31f*(Mathf.PerlinNoise(24+x*.009f,34+z*.009f)-.5f)
                       + 12f*(Mathf.PerlinNoise(71+x*.027f,43+z*.027f)-.5f);
            float north=Mathf.SmoothStep(0,1,(z+655)/1340f);
            float hills=12+136*north+wave;
            float radius = Mathf.Sqrt(x*x+z*z);
            if (radius>1040) hills+=Mathf.SmoothStep(0,1,(radius-1040)/165f)*(79+wave*2);
            // Scallop the inner shore beyond the rail shelf. Keep the water under
            // the crossings and the approach to the harbour unchanged.
            float inlet = 0;
            if (z > -730 && z < -330 && cell.distance > 48)
            {
                float headlands = 32*Mathf.Sin(x*.034f) + 15*Mathf.Sin(x*.071f) + wave;
                inlet = headlands * Mathf.SmoothStep(0,1,(cell.distance-48)/42)
                    * Mathf.SmoothStep(0,1,(200-Mathf.Abs(z+530))/70f);
            }
            float coast = Mathf.SmoothStep(0,1,(-z-470+wave*3.1f+inlet)/175)
                        * Mathf.SmoothStep(0,1,(814-Mathf.Abs(x-24)+wave*2.7f)/190);
            hills = Mathf.Lerp(hills,-9+wave*.43f,coast);
            float bank = BankDistance(x,z);
            // Set the foot of the north slope back from the lake. A narrow green
            // shelf separates the snow line from the water instead of a sheer wall.
            float shelfBank = Mathf.SmoothStep(0,1,(z-292)/70f) * Mathf.SmoothStep(0,1,(cell.distance-42)/45);
            if (shelfBank>0 && bank > -145)
            {
                float shelfLevel = WaterLevel + 2.8f - bank*.25f + wave*.32f;
                float reach = 97 + Mathf.Clamp(wave*2,-24,24) + 23*Mathf.Sin(x*.044f);
                hills = Mathf.Lerp(hills,shelfLevel,shelfBank*Mathf.SmoothStep(0,1,(bank+reach)/(reach-6)));
            }
            hills = Mathf.Lerp(hills,61+wave*.42f,Mathf.SmoothStep(0,1,(bank-34)/52));
            float land=cell.rail-Mathf.Lerp(.43f,.32f,cell.platform);
            float width=6+14*cell.platform+Mathf.Max(0,wave*.36f);
            float shelf=Mathf.SmoothStep(0,1,(cell.distance-width)/25);
            float far=Mathf.SmoothStep(0,1,(cell.distance-24)/65);
            float canyon=Mathf.SmoothStep(0,1,(z+435)/190)*Mathf.SmoothStep(0,1,(Mathf.Abs(x)-525)/155);
            float pass=Mathf.SmoothStep(0,1,(z-495)/145);
            float steep=Mathf.Max(canyon,pass)*(1-cell.platform);
            float ravine = Mathf.PerlinNoise(31+x*.012f,61+z*.012f);
            float drop=Mathf.Min(land+9,Mathf.Lerp(38,66,ravine)+wave*.34f);
            float shoulder=cell.side>0 ? -drop : Mathf.Lerp(10,26,ravine)+wave*.64f;
            float rim=Mathf.Lerp(hills,land+shoulder,steep*(1-far));
            // Broad shelves catch the light under the sandstone cap at Koperklif.
            float mesa = Dryness(new Vector3(x,land,z))*Mathf.SmoothStep(0,1,(cell.distance-16)/20);
            float step = Mathf.Repeat(rim,12);
            rim += mesa*(12*Mathf.SmoothStep(0,1,(step-3)/6)-step)*.76f;
            rim=Mathf.Lerp(rim,land+23+wave*.38f,cell.portal*(1-far));
            float profile=Mathf.Lerp(land,rim,shelf);
            // Inland viaducts span mountain valleys. Only coastal crossings reach sea level.
            float basin = Mathf.Max(-9,land-36-14*ravine+wave*.32f);
            float bridge=Mathf.SmoothStep(0,1,(cell.distance-9-wave*.33f)/72);
            float height = Mathf.Lerp(profile,basin,cell.gap*(1-bridge));
            // Bury the rectangular water mesh under an irregular rim. A low
            // crossing retains rail clearance where the rim meets the rail shelf.
            if (Mathf.Abs(bank)<64)
            {
                float lip = WaterLevel+Mathf.Clamp(2.4f-bank*.36f,-4.5f,18f)+wave*.13f;
                if (cell.distance<18) lip=Mathf.Min(lip,cell.rail-1.6f);
                float blend = Mathf.SmoothStep(0,1,(64-Mathf.Abs(bank))/52);
                height = Mathf.Lerp(height,Mathf.Max(height,lip),blend);
            }
            return height;
        }

        // Sample actual terrain vertices, one candidate per 8 m patch. Vary density
        // over longer stretches to alternate woods and open views from the cab.
        void Vegetation(Vector3 p, Ground cell, float slope)
        {
            if (cell.clearing || (cell.station && cell.distance<21) ||
                ((cell.gap>0 || cell.portal>0) && cell.distance<17) ||
                cell.distance<5 || p.y<.1f) return;
            bool lake = BankDistance(p.x,p.z) >= 0;
            if (lake && p.y < 82) return;
            bool dry = Dryness(p) > .6f;
            bool snow = p.y > 130;
            bool verge = cell.distance < 10;
            bool bank = lake ? p.y < 82.5f : p.y < .6f;
            float cover = Mathf.SmoothStep(0,1,(Mathf.PerlinNoise(50+p.x*.012f,50+p.z*.012f)-.26f)/.48f);
            bool forest = p.x>545 && p.z>-520 && !snow;
            bool far = cell.distance>=76;
            float density = verge ? .84f : forest ? Mathf.Lerp(.35f,.97f,cover) : Mathf.Lerp(.16f,.86f,cover);
            if (far) density *= forest ? .63f : .32f;
            if (dry) density *= .55f;
            if (random.NextDouble() > density) return;
            // A cluster needs a supporting shelf over its entire footprint. Keep
            // vertical faces bare and build rock groups at their toes instead.
            if (slope > 3.3f) return;
            if (!bank && !snow && !dry && cell.distance>16 && slope>1.3f && random.NextDouble()<.24)
            {
                float size = 1.5f+(float)random.NextDouble()*.75f;
                if (props) props.Place(slope>2 ? "crags" : "terrace",root,p-Up*(slope*1.65f),random.Next(360),size);
                return;
            }

            int roll = random.Next(100);
            string key;
            if (bank) key = "reeds";
            else if (verge || slope > 1.65f)
            {
                if (snow) key = slope < .6f && roll < 45 ? "drift" : "snowRock";
                else if (dry) key = slope < .6f && roll < 56 ? "agave" : "boulder";
                else if (slope > 2.8f) key = cell.distance > 15 && roll < 18 ? "cliffLedge" : "rock";
                else key = roll < 28 ? "grassTuft" : roll < 45 ? "flowers" : roll < 58 ? "blossom" : roll < 81 ? "bush" : "rock";
            }
            else if (dry) key = roll < 10 ? "spire" : roll < 44 ? "cactus" : roll < 74 ? "scrub" : "boulder";
            else if (snow) key = roll < 34 ? "snowRock" : roll < 74 ? "snowPine" : "frostFir";
            else if (lake && p.y < 86) key = roll < 60 ? "willow" : "birch";
            else if (forest) key = roll < 8 ? "maple" : roll < 25 ? "birch" : roll < 66 ? "beech" : roll < 88 ? "chestnut" : "oak";
            else if (far) key = "farPine";
            else if (p.y > 95) key = roll < 20 ? "granite" : roll < 58 ? "pine" : "fir";
            else key = roll < 25 ? "birch" : roll < 60 ? "oak" : roll < 80 ? "pine" : "granite";

            float scale = .8f + (float)random.NextDouble()*.55f;
            if (!verge && !bank && key!="scrub" && key!="cactus" && key!="spire")
                scale *= far ? 1.7f : forest ? 1.3f : 1.55f;
            float sink = key == "cliffLedge" ? .85f : Mathf.Min(.65f,slope*.29f);
            if (props && props.Place(key,root,p-Up*sink,random.Next(360),scale)) return;
            Cone(p-Up*.5f,1.3f,verge ? 1.7f : 5,snow ? Snow : dry ? Sand : Pine,6);
        }

        // Find the actual waterline along the grid, so the first planks
        // overlap the beach even if the shape of the bank changes.
        void Landing(Vector3[,] points, int x, int z, float level)
        {
            if (!props) return;
            x = Half+x/Grid;
            int start = Half+z/Grid;
            for (z=start; z>start-84/Grid; z--)
            {
                Vector3 a=points[x,z], b=points[x,z-1];
                if (a.y<level || b.y>=level) continue;
                var shore=Vector3.Lerp(a,b,Mathf.InverseLerp(a.y,b.y,level));
                props.Place("jetty",root,shore+Vector3.forward*.6f,180,1.3f);
                props.Place("boat",root,shore+new Vector3(2,0,-3),-14);
                props.Place("reeds",root,shore+new Vector3(-1.5f,0,0),27);
                props.Place("reeds",root,shore+new Vector3(-2,0,0),84,.8f);
                break;
            }
        }

        // Each vista is framed from a specific approach along the sampled track.
        // Flatten only its footprint, feather into the hillside and keep the rail
        // shelf intact. Clear a widening sightline instead of clearing a whole tile.
        void Vistas(Vector3[,] points, Ground[,] cells)
        {
            if (!props) return;
            Vector3 centre = default;
            void Site(int line, int sample, int x, float y, int z, float radius)
            {
                centre = new Vector3(x,y,z);
                var camera = Lines[line][sample]+Up*2.6f;
                var origin = new Vector2(camera.x,camera.z);
                var axis = new Vector2(x,z)-origin;
                float pad = radius+16;
                int left = Half+Mathf.FloorToInt((Mathf.Min(camera.x,x)-pad)/Grid);
                int right = Half+Mathf.CeilToInt((Mathf.Max(camera.x,x)+pad)/Grid);
                int near = Half+Mathf.FloorToInt((Mathf.Min(camera.z,z)-pad)/Grid);
                int far = Half+Mathf.CeilToInt((Mathf.Max(camera.z,z)+pad)/Grid);
                for (int u=left; u<=right; u++)
                for (int v=near; v<=far; v++)
                {
                    ref Vector3 p = ref points[u,v];
                    ref Ground cell = ref cells[u,v];
                    Vector2 delta = new Vector2(p.x,p.z)-origin;
                    float t = Mathf.Clamp01(Vector2.Dot(delta,axis)/axis.sqrMagnitude);
                    float d = (delta-axis).magnitude;
                    float lateral = (delta-axis*t).magnitude;
                    float width = Mathf.Lerp(4,radius+4,t);
                    if (d < radius+5 || lateral < width) cell.clearing = true;
                    if (cell.distance < 10 || cell.station || cell.tunnel || cell.portal > 0) continue;
                    float weight = Mathf.SmoothStep(0,1,(cell.distance-10)/10);
                    float ledge = Mathf.SmoothStep(0,1,(pad-d)/12);
                    p.y = Mathf.Lerp(p.y,y,weight*ledge);
                    // Trim obstructing crests, leaving the skyline behind the site.
                    if (t <= 0 || t >= 1 || d <= radius+4) continue;
                    float ceiling = Mathf.Lerp(camera.y,y,t)-1;
                    float cut = Mathf.SmoothStep(0,1,(width+8-lateral)/10);
                    p.y = Mathf.Lerp(p.y,Mathf.Min(p.y,ceiling),cut*weight*(1-ledge));
                }
            }
            void Art(string key, float x, float z, float yaw, float size=1) =>
                props.Place(key,root,centre+new Vector3(x,0,z),yaw,size);

            // Coastal headland, then the orchard hamlet on the inland bend.
            Site(0,12,-388,5,-522,18);
            Art("cottage",-7,1,156,1.65f);
            Art("house",7,4,202,1.5f);
            Art("oak",1,9,24,2.1f);
            Art("fir",-15,4,87,2.4f);
            Art("birch",12,-4,30,1.65f);
            Art("granite",-12,-7,42,2.3f);
            Site(0,154,-92,4,-840,13);
            Art("mill",0,0,-38,1.55f);
            Art("cottage",7,4,-36);
            Art("oak",-7,-3,26,1.4f);
            Art("bush",-8,1,16,1.5f);
            Art("flowers",2,4,0,1.5f);
            Art("birch",8,-5,12,1.4f);
            Art("hay",-5,5,12);
            Site(0,397,460,24,-856,19);
            Art("church",1,4,202);
            Art("cottage",-11,-6,148);
            Art("house",8,-8,221);
            Art("blossom",-6,-7,15);
            Art("oak",14,3,80,1.45f);
            Art("birch",-12,5,12,1.2f);

            // Past the tunnel mouth, then the fortress above the long viaduct.
            Site(0,736,728,56,-184,14);
            Art("barn",0,0,126,1.5f);
            Art("hay",5,-6,36);
            Art("cabin",-7,6,137);
            Art("fir",-10,0,34,1.55f);
            Art("birch",6,7,5,1.4f);
            Site(0,928,832,68,272,22);
            Art("fort",0,0,163,1.06f);
            Art("pine",-16,-10,5,1.6f);
            Art("granite",13,-12,136,2);
            Art("fir",16,-9,45);
            Art("pine",18,-5,18,1.4f);
            Art("granite",-9,-16,23,2);
            Art("birch",-12,-15,110,1.55f);

            // The chalet roofs sit just above the lip of the valley on the way out of Wolkenpas.
            Site(0,1344,4,150,833,21);
            Art("chalet",0,-2,172,1.35f);
            Art("aFrame",13,3,200,1.18f);
            Art("alpineHut",-13,4,145,1.23f);
            Art("log",-7,-7,14,1.5f);
            Art("drift",4,-8,68,2);
            Art("frostFir",-16,-5,57,1.9f);
            Art("snowPine",-12,-7,85,1.4f);
            Art("snowPine",7,1,6,2.1f);
            Art("frostFir",16,-4,45,2);
            Art("snowRock",12,-8,30,1.6f);
            Site(0,1638,-733,113,507,18);
            Art("ranch",-7,2,24,1.3f);
            Art("adobe",7,-4,-15,1.4f);
            Art("cart",-1,7,53);
            Art("barrels",-4,8,-17);
            Art("cactus",13,6,47,1.55f);
            Art("boulder",12,9,13,1.6f);
            Art("agave",-12,5,11,1.8f);

            // Broken abbey at the snow line, sandstone window over the western gorge.
            Site(0,1421,-164,145,684,18);
            Art("abbey",0,8,7);
            Art("snowRock",-9,4,22,2);
            Art("frostFir",-11,-4,40,1.45f);
            Art("drift",4,10,5,1.8f);
            Site(0,1741,-896,81,352,20);
            Art("arch",0,0,14,1.35f);
            Art("spire",-15,-6,31,1.75f);
            Art("boulder",14,6,15,2);
            Art("cactus",11,8,94);
            Art("agave",10,8,10,1.5f);
            Art("boulder",-14,7,40,2);
            Art("boulder",-17,5,80,1.4f);
            Art("cactus",-16,8,68,1.6f);

            // Both optional lines get their own reveal from the bridge.
            Site(1,118,204,.28f,-704,12);
            Art("watermill",-10,0,-68,1.1f);
            Art("barn",4,-6,-54);
            Art("hay",1,-2,32);
            Art("willow",8,-2,35,1.5f);
            Art("blossom",1,7,90,1.3f);
            Art("granite",-6,12,10,1.5f);
            Art("willow",6,5,13,1.25f);
            Art("reeds",-14,5,25);
            Art("reeds",-13,6,42,1.2f);
            props.Place("jetty",root,new Vector3(189,0,-698),-70);
            props.Place("boat",root,new Vector3(184,0,-704),38,1.4f);
            props.Place("balloon",root,new Vector3(271,25,-674),10,1.5f);
            props.Place("balloonBlue",root,new Vector3(316,38,-705),65);
            Site(2,157,204,84,224,16);
            Art("castle",0,0,18,1.25f);
            Art("willow",-11,7,60);
            Art("granite",12,-8,17,1.8f);
            Art("pine",14,6,35,1.65f);
            Art("pine",16,1,18,1.2f);
            Art("granite",12,11,45,2);
            Art("birch",-14,-4,45,1.6f);
            Art("bush",-9,12,5,1.6f);
            props.Place("boat",root,new Vector3(174,82,220),63,1.35f);
        }

        static float Dryness(Vector3 p) =>
            Mathf.SmoothStep(0,1,(-p.x-505)/130)*Mathf.SmoothStep(0,1,(p.z+32)/170)
            *(1-Mathf.SmoothStep(0,1,(p.y-104)/41));

        static Color TerrainWeights(Vector3 p, Vector3 normal)
        {
            float patches = Mathf.PerlinNoise(18+p.x*.018f,42+p.z*.018f);
            float cliff = 1-Mathf.SmoothStep(0,1,(normal.y-.45f-.09f*patches)/.41f);
            float dry = Dryness(p);
            float shoreHeight = BankDistance(p.x,p.z)>-12 ? WaterLevel : 0;
            // Sand collects in pockets. Let the grass reach the water between them.
            float pocket = Mathf.SmoothStep(0,1,(patches-.31f)/.39f);
            float beach = 1-Mathf.SmoothStep(0,1,(p.y-shoreHeight+1.6f-3.1f*pocket)/2.8f);
            float sand = Mathf.Max(dry,beach*(1-cliff));
            float snow = Mathf.SmoothStep(0,1,(p.y-119-14*patches)/10)
                         *Mathf.Lerp(.30f,1,Mathf.SmoothStep(0,1,(normal.y-.36f)/.46f));
            float rock = cliff*(1-sand);
            return new Color((1-snow)*(1-sand-rock),(1-snow)*rock,(1-snow)*sand,snow);
        }

        Vector3[,] Terrain()
        {
            var cells=Heights();
            var points=new Vector3[Size,Size];
            for (int i=0;i<Size;i++)
            for (int j=0;j<Size;j++)
            {
                int x=(i-Half)*Grid, z=(j-Half)*Grid;
                points[i,j]=new Vector3(x,Elevation(x,z,cells[i,j]),z);
            }
            Vistas(points,cells);
            BayGroves(points,cells);
            GroundShade(cells);
            const int tile=32, stride=tile+1;
            for (int i=0;i<Size-1;i+=tile)
            for (int j=0;j<Size-1;j+=tile)
            {
                // Use a coarse fan away from the railway. Keep the 4 m border shared
                // with adjacent tiles, including the ones with a detailed rail shelf.
                bool detailed=false;
                for (int u=i;u<=i+tile && !detailed;u+=4)
                    for (int v=j;v<=j+tile;v+=4)
                        if (cells[u,v].distance<78) { detailed=true; break; }

                int Index(int x,int z) => (x-i)*stride+z-j;
                void Triangle(int a,int b,int c)
                {
                    indices.Add(a);
                    indices.Add(b);
                    indices.Add(c);
                }

                for (int x=i;x<=i+tile;x++)
                for (int z=j;z<=j+tile;z++)
                {
                    var p = points[x,z];
                    var across = points[Mathf.Min(x+1,Size-1),z]-points[Mathf.Max(x-1,0),z];
                    var along = points[x,Mathf.Min(z+1,Size-1)]-points[x,Mathf.Max(z-1,0)];
                    var normal = Vector3.Cross(along,across).normalized;
                    Color weights = TerrainWeights(p,normal);
                    vertices.Add(p);
                    terrainNormals.Add(normal);
                    // Layer ratios carry the surface type. Their sum stores the canopy shade.
                    if (terrainMaterial) colors.Add(weights * (1 - cells[x,z].shade));
                    else
                    {
                        var tint = (Color)new Color32(139,159,59,255)*weights.r
                                 + (Color)new Color32(116,127,179,255)*weights.g
                                 + (Color)new Color32(202,149,122,255)*weights.b
                                 + (Color)new Color32(223,230,243,255)*weights.a;
                        colors.Add(linear ? tint.linear : tint);
                    }
                }
                // The opposite bank is in view from Baaihaven. Use the same 4 m
                // triangles as the near bank there, including for tree placement.
                var corner = points[i,j];
                bool innerBank = corner.z >= -640 && corner.z < -384 && Mathf.Abs(corner.x+64) < 704;
                bool lakeBank = corner.z == 384 && Mathf.Abs(corner.x+64)<320;
                if (!detailed && !innerBank && !lakeBank)
                {
                    for (int u=i;u<i+tile;u+=8)
                    for (int v=j;v<j+tile;v+=8)
                    {
                        int centre=Index(u+4,v+4);
                        for (int k=0;k<8;k++)
                        {
                            Triangle(centre,Index(u,v+k),Index(u,v+k+1));
                            Triangle(centre,Index(u+8,v+k+1),Index(u+8,v+k));
                            Triangle(centre,Index(u+k+1,v),Index(u+k,v));
                            Triangle(centre,Index(u+k,v+8),Index(u+k+1,v+8));
                        }
                    }
                    Flush("Bergketen",true,terrainMaterial);
                    continue;
                }
                for (int x=i;x<i+tile;x++)
                for (int z=j;z<j+tile;z++)
                {
                    int a=Index(x,z);
                    Triangle(a,a+1,a+stride+1);
                    Triangle(a,a+stride+1,a+stride);
                }
                Flush("Bergflank",true,terrainMaterial);
                if (!detailed) continue;
                for (int x=i;x<i+tile;x+=2)
                for (int z=j;z<j+tile;z+=2)
                {
                    int u=x+random.Next(2), v=z+random.Next(2);
                    var p=points[u,v];
                    float slope=0;
                    for (int dx=-1;dx<=1;dx++)
                    for (int dz=-1;dz<=1;dz++)
                    {
                        var neighbour=points[Mathf.Max(0,u+dx),Mathf.Max(0,v+dz)];
                        slope=Mathf.Max(slope,Mathf.Abs(p.y-neighbour.y));
                    }
                    Vegetation(p,cells[u,v],slope);
                }
                Flush("Naaldbos");
            }
            // Groups on the high slopes break up the bare snow fields. Sample each
            // trunk separately and keep the paths to the lookout points open.
            var grove = new System.Random(135);
            for (int x=4; x<Size-4; x+=6)
            for (int z=4; z<Size-4; z+=6)
            {
                var centre=points[x,z];
                if (!props || centre.y<138 || centre.z<570 || cells[x,z].distance>84 ||
                    Mathf.PerlinNoise(centre.x*.016f+57,centre.z*.016f+10)<.5f) continue;
                for (int j=0;j<7;j++)
                {
                    var p=centre+new Vector3(grove.Next(-11,12),0,grove.Next(-11,12));
                    Ground cell=cells[Half+Mathf.RoundToInt(p.x/Grid),Half+Mathf.RoundToInt(p.z/Grid)];
                    if (cell.clearing || cell.distance<15 || cell.platform>0 || cell.tunnel || cell.portal>0) continue;
                    p.y=TerrainY(points,p);
                    if (p.y<130 || Mathf.Abs(p.y-centre.y)>6) continue;
                    props.Place(j%3==0 ? "frostFir" : "snowPine",root,p-Up*.35f,grove.Next(360),grove.Next(12,24)*.1f);
                }
            }
            Skyline(points);
            Trackside(points,cells);
            Water(points,0,0,0,1304,1304);
            Flush("Kustwater",false,waterMaterial);
            Landing(points,44,272,WaterLevel);
            Landing(points,-448,-776,0);
            Landing(points,-476,-776,0);
            Water(points,0,WaterLevel,LakeZ,LakeX,LakeHalfDepth);
            Flush("Spiegelmeerwater",false,waterMaterial);
            return points;
        }

        // Bake a broad footprint into the terrain before batching. Beyond the
        // real-time shadow distance this keeps each grove visually grounded.
        void GroundShade(Ground[,] cells)
        {
            foreach (Transform item in root)
            {
                float radius=item.name switch {
                    "oak" or "birch" or "fir" or "farPine" => 3.8f,
                    "granite" => 2.4f,
                    "beech" or "cottage" or "house" => 6f,
                    _ => 0
                };
                if (radius==0) continue;
                radius*=item.localScale.x;
                var p=item.localPosition;
                int cx=Half+Mathf.RoundToInt(p.x/Grid), cz=Half+Mathf.RoundToInt(p.z/Grid);
                int reach=Mathf.CeilToInt(radius/Grid);
                for (int i=Mathf.Max(0,cx-reach);i<=Mathf.Min(Size-1,cx+reach);i++)
                for (int j=Mathf.Max(0,cz-reach);j<=Mathf.Min(Size-1,cz+reach);j++)
                {
                    float dx=(i-Half)*Grid-p.x, dz=(j-Half)*Grid-p.z;
                    float cover=Mathf.Clamp01(1-(dx*dx+dz*dz)/(radius*radius));
                    cells[i,j].shade=Mathf.Max(cells[i,j].shade,.55f*cover*cover);
                }
            }
        }

        // A separate seed keeps the shore groves independent of trackside planting.
        void BayGroves(Vector3[,] points, Ground[,] cells)
        {
            if (!props) return;
            var occupied = new HashSet<Vector2Int>();
            var rng = new System.Random(488);
            for (int x=-608; x<604; x+=rng.Next(32,74))
            {
                int z=-620;
                while (z < -468 && points[Half+x/Grid, Half+z/Grid].y < 1) z+=Grid;
                int depth=rng.Next(0,4)==0 ? rng.Next(50,96) : rng.Next(5,26);
                int count=rng.Next(5,12);
                for (int k=0;k<count;k++)
                {
                    int i=Half+x/Grid+rng.Next(-5,6);
                    int j=Half+(z+depth)/Grid+rng.Next(-3,4);
                    var p=points[i,j];
                    var cell=cells[i,j];
                    if (cell.clearing || cell.distance<90 || p.z>=-384 || p.y<-.3f || p.y>36) continue;
                    bool stone=p.y<1.6f || k%5==0;
                    string key=stone ? "granite" : k%4==0 ? "beech" : k%3==0 ? "oak" : "farPine";
                    float scale=stone ? rng.Next(23,39)*.1f : rng.Next(15,29)*.1f;
                    int yaw=rng.Next(360);
                    if (occupied.Add(new Vector2Int(i,j))) props.Place(key,root,p-Up*(stone ? .75f : .45f),yaw,scale);
                }
            }
            // The coarse terrain fans retain every vertex along their edges.
            // Plant on those edges so distant trunks always touch the mesh.
            for (int x=-576;x<576;x+=rng.Next(72,135))
            for (int k=0;k<10;k++)
            {
                int i=Half+x/Grid+rng.Next(-7,8), j=Half+8*rng.Next(-12,-9);
                var p=points[i,j];
                if (cells[i,j].distance<90 || cells[i,j].clearing || !occupied.Add(new Vector2Int(i,j))) continue;
                props.Place(k%4==0 ? "beech" : "farPine",root,p-Up*.55f,rng.Next(360),rng.Next(19,34)*.1f);
            }
            for (int x=-232;x<232;x+=rng.Next(43,83))
            for (int k=0;k<8;k++)
            {
                int i=Half+x/Grid+rng.Next(-5,6), j=Half+rng.Next(101,114);
                var p=points[i,j];
                if (p.y<WaterLevel+.5f || p.y>103 || cells[i,j].distance<90 || cells[i,j].clearing ||
                    Mathf.Abs(points[i,j+1].y-points[i,j-1].y)>4 ||
                    !occupied.Add(new Vector2Int(i,j))) continue;
                props.Place(k%4==0 ? "granite" : "farPine",root,p-Up*.6f,rng.Next(360),rng.Next(15,27)*.1f);
            }
            for (int i=Half-60;i<Half+60;i+=rng.Next(16,28))
            {
                int j=Half+110;
                float ledge=rng.Next(91,106);
                while (j<Half+125 && points[i,j].y<ledge) j++;
                if (cells[i,j].distance<90 || cells[i,j].clearing) continue;
                var p=points[i,j];
                props.Place("crags",root,p-Up*6,rng.Next(-46,46),rng.Next(19,34)*.1f);
                var foot=points[i+2,j-2];
                if (foot.y>WaterLevel && !cells[i+2,j-2].clearing && cells[i+2,j-2].distance>=90)
                    props.Place("granite",root,foot-Up*2,rng.Next(360),4.5f);
            }
        }

        // Alternate planted and open shoulders. Use the same triangle diagonal
        // as the rail shelf so flowers, tree trunks and the bridge feet touch ground.
        void Trackside(Vector3[,] points, Ground[,] cells)
        {
            if (!props) return;
            var rng = new System.Random(214);
            foreach (var path in Lines)
            for (int i=4;i<path.Length-3;i+=rng.Next(4,10))
            {
                Vector3 p=path[i], forward=(path[i+1]-path[i-1]).normalized;
                // Keep the entire fan clear where the two tracks run side by side.
                if (NearJunction(FirstFork) || NearJunction(FirstMerge) ||
                    NearJunction(SecondFork) || NearJunction(SecondMerge)) continue;
                bool NearJunction(int knot) => (p-Lines[0][knot*Samples]).sqrMagnitude<68*68;
                Vector3 side=Vector3.Cross(Up,forward).normalized*(rng.Next(2)==0 ? 1 : -1);
                bool winter=p.y>132, dry=Dryness(p)>.6f;
                // Along both high bridges, build the rock formations up from the
                // valley floor. Leave the leading edge and the fortress sightline free.
                if (path==Lines[0] && (i is >940 and <992 or >1746 and <1816))
                {
                    bool mine=i>1700;
                    var basePoint=p+side*rng.Next(11,17);
                    basePoint.y=TerrainY(points,basePoint);
                    if (basePoint.y>0 && basePoint.y<p.y-20)
                    {
                        props.Place(mine ? "spire" : "crags",root,basePoint-Up*2.7f,rng.Next(360),mine ? 1.8f : 2.8f);
                        var foot=basePoint-forward*5;
                        foot.y=TerrainY(points,foot);
                        props.Place(mine ? "boulder" : "fir",root,foot-Up*.55f,rng.Next(360),2.3f);
                    }
                    continue;
                }
                bool woods=p.x>630 && p.z>-520 && !winter;
                float cover=Mathf.PerlinNoise(p.x*.018f+34,p.z*.018f+52);
                if (cover < .32f && !woods) continue;
                bool tree = woods || cover>.55f;
                float reach=tree ? rng.Next(8,13) : rng.Next(5,8);
                Vector3 centre=p+side*reach;
                if (tree)
                {
                    string key=winter ? "frostFir" : dry ? "cactus" : woods ? (rng.Next(6)==0 ? "maple" : "beech")
                        : p.y>65 ? "fir" : rng.Next(2)==0 ? "birch" : "oak";
                    Grow(key,centre,rng.Next(11,17)*.1f,.32f);
                }
                Grow(winter ? "snowRock" : dry ? "scrub" : "bush",p+side*5.7f-forward,1.3f,.09f);
                Grow(winter ? "drift" : dry ? "agave" : "flowers",p+side*4.4f+forward*.9f,1.45f,.03f);
                if (!winter && !dry) Grow("grassTuft",p+side*4.1f+forward*1.7f,1.4f,.02f);

                void Grow(string key,Vector3 position,float scale,float sink)
                {
                    Ground cell=cells[Half+Mathf.RoundToInt(position.x/Grid),Half+Mathf.RoundToInt(position.z/Grid)];
                    if (cell.clearing || cell.platform>.1f || cell.gap>0 || cell.tunnel || cell.distance<2) return;
                    if (cell.portal>.65f && reach>=8) return;
                    position.y=TerrainY(points,position);
                    if (Mathf.Abs(position.y-p.y)>2.8f ||
                        position.y<(BankDistance(position.x,position.z)>0 ? WaterLevel : 0)) return;
                    props.Place(key,root,position-Up*sink,rng.Next(360),scale);
                }
            }
        }

        void Skyline(Vector3[,] points)
        {
            if (!props) return;
            // Keep the open sea visible to the south. Line the western gorge with mesas.
            for (int i=0;i<64;i++)
            {
                float angle = (i+random.Next(5)*.11f)*Mathf.PI*2/64;
                Vector3 p = new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle))*random.Next(1190,1270);
                if (p.z < -840 && Mathf.Abs(p.x)<800) continue;
                bool west = p.x < -990 && p.z>0 && p.z<670;
                p.y=TerrainY(points,p)-56;
                for (int j=0;j<8;j++)
                {
                    float t = Mathf.PI*j/4;
                    var edge = p+new Vector3(Mathf.Cos(t),0,Mathf.Sin(t))*78;
                    p.y=Mathf.Min(p.y,TerrainY(points,edge)-14);
                }
                props.Place(west ? "mesa" : i%3==0 ? "peak" : "ridgePair",root,p,
                    90-angle*Mathf.Rad2Deg+random.Next(-25,26),random.Next(35,63)*.1f);
            }
            for (int i=0;i<105;i++)
            {
                Vector3 p = new(random.Next(-1330,1331),random.Next(228,331),random.Next(-1330,1331));
                props.Place(i%3==0 ? "wisps" : "cloud",root,p,random.Next(180),random.Next(3,8));
            }
        }

        void Water(Vector3[,] points,float x,float y,float z,float w,float h)
        {
            // StylizedWater computes fog at vertices. A single 2.6 km quad interpolates
            // fog from beyond the camera even at the near shore. Keep one draw per lake.
            int nx = Mathf.CeilToInt(w / 8), nz = Mathf.CeilToInt(h / 8);
            for (int j = 0; j <= nz; j++)
            for (int i = 0; i <= nx; i++)
            {
                int a = vertices.Count, b = a + nx + 1;
                var p = new Vector3(x - w + 2*w*i/nx, y, z - h + 2*h*j/nz);
                vertices.Add(p);
                // At a grazing angle the camera sees the bank behind the water,
                // not the bed below it. Store the vertical depth in vertex alpha.
                float depth = y-TerrainY(points,p);
                byte alpha = waterMaterial ? (byte)Mathf.RoundToInt(255*Mathf.Clamp01(depth/10f)) : (byte)255;
                colors.Add(new Color32(55,136,172,alpha));
                if (i == nx || j == nz) continue;
                indices.Add(a); indices.Add(b); indices.Add(b + 1);
                indices.Add(a); indices.Add(b + 1); indices.Add(a + 1);
            }
        }

        static float TerrainY(Vector3[,] points, Vector3 local)
        {
            float x=Half+local.x/Grid, z=Half+local.z/Grid;
            int i=Mathf.Clamp(Mathf.FloorToInt(x),0,Size-2), j=Mathf.Clamp(Mathf.FloorToInt(z),0,Size-2);
            float u=Mathf.Clamp01(x-i), v=Mathf.Clamp01(z-j);
            return points[i,j].y*(1-Mathf.Max(u,v))+points[i+1,j+1].y*Mathf.Min(u,v)
                 + (u>v ? points[i+1,j].y*(u-v) : points[i,j+1].y*(v-u));
        }

        void Span(int line,Vector3[] path,int start,Vector3[,] terrain)
        {
            int girder = line==2 ? Pine : line==1 || Dryness(path[start])>.5f ? 0x9A6146 : Red;
            Vector3 Side(int i) => Vector3.Cross(Up,path[Mathf.Min(i+1,path.Length-1)]-path[Mathf.Max(0,i-1)]).normalized;
            for (int i=start; i<start+Samples; i++)
            {
                var a=path[i];
                var b=path[i+1];
                var left=Side(i);
                var right=Side(i+1);
                float k=(i+.5f)/Samples;
                bool bridge=Bridge(line,k);
                float width=bridge ? 2.5f : 2.1f;
                Vector3 deck=Up*.18f;
                if (bridge)
                    Quad(a-left*width-deck,b-right*width-deck,b+right*width-deck,a+left*width-deck,0x885642);
                else
                {
                    // Low ballast bed with sloped shoulders, as in the campaign track kit (3 m top, 4.3 m foot).
                    Vector3 top=Up*.23f, foot=Up*.49f;
                    Quad(a-left*1.5f-top,b-right*1.5f-top,b+right*1.5f-top,a+left*1.5f-top,0xAC7F75);
                    Quad(a+left*1.5f-top,b+right*1.5f-top,b+right*2.15f-foot,a+left*2.15f-foot,0x906959);
                    Quad(a-left*2.15f-foot,b-right*2.15f-foot,b-right*1.5f-top,a-left*1.5f-top,0x906959);
                }
                if (bridge)
                {
                    for (int sign=-1;sign<=1;sign+=2)
                    {
                        Vector3 p=a+left*sign*2.35f, q=b+right*sign*2.35f;
                        Beam(p-Up*.62f,q-Up*.62f,.34f,1.05f,girder);
                        Beam(p+Up*.93f,q+Up*.93f,.13f,.13f,Gold);
                        Beam(p-Up*.21f,p+Up*.95f,.13f,.13f,Iron);
                    }
                }
                if (Tunnel(line,k)) Vault(a,b,left,right,i);
            }
            Flush("Baan en gewelf",true);
            for (int i=start; i<start+Samples; i++)
            {
                Vector3 a=path[i], b=path[i+1], l=Side(i), r=Side(i+1);
                float k=(i+.5f)/Samples;
                for (int sign=-1; sign<=1; sign+=2)
                {
                    // Match the 2.58 m gauge and the chunky 15 cm rail profile of the campaign track kit.
                    Rail(a+l*(sign*1.29f),b+r*(sign*1.29f),l,r);
                }
                int sleepers=Mathf.Max(1,Mathf.RoundToInt(Vector3.Distance(a,b)/.75f));
                for (int j=0;j<sleepers;j++)
                {
                    float t=(j+.5f)/sleepers;
                    // Kit sleeper: 0.50 x 0.17 m, 3.5 m long, top 15 cm under the rail head, soft edges.
                    Vector3 middle=Vector3.Lerp(a,b,t)-Up*.235f;
                    Vector3 side=Vector3.Lerp(l,r,t).normalized;
                    Vector3 across=side*(Bridge(line,k) ? 1.95f : 1.75f+((i*7+j*3)%5-2)*.025f);
                    int timber=((i*3+j)%7) switch { 0 or 4 => 0xEBA462, 2 => 0x9A6146, _ => 0xDB945C };
                    float width=Mathf.Min(.50f,Vector3.Distance(a,b)/sleepers*.8f);
                    Sleeper(middle-across,middle+across,width,.17f,.045f,timber);
                    for (int sign=-1;sign<=1;sign+=2)
                    {
                        Vector3 seat=middle+side*(sign*1.29f)+Up*.1f;
                        Beam(seat-side*.17f,seat+side*.17f,.30f,.032f,Iron);
                        Vector3 along=Vector3.Cross(side,Up);
                        for (int bolt=-1;bolt<=1;bolt+=2)
                        {
                            Vector3 head=seat+along*(bolt*.07f)+side*(bolt*.12f)+Up*.03f;
                            Beam(head-Up*.025f,head+Up*.025f,.055f,.055f,Iron);
                        }
                    }
                }
                if (Bridge(line,k) && i%6==0)
                {
                    var foot = new Vector3(a.x,Mathf.Min(a.y-3,TerrainY(terrain,a)-1.4f),a.z);
                    var crown = a-Up*1.8f;
                    Beam(foot,crown,3.8f,3,Stone);
                    for (float height=8; height<crown.y-foot.y-2; height+=8)
                        Beam(foot+Up*height,foot+Up*(height+.46f),3.98f,3.18f,0x887C86);
                    Beam(foot,foot+Up*2.4f,4.4f,3.6f,0x5D6EAC);
                    Beam(a-l*2.62f-Up*1.38f,a+l*2.62f-Up*1.38f,2,1.05f,Sand);
                    int next=Mathf.Min(i+6,path.Length-1);
                    for (int sign=-1;sign<=1;sign+=2)
                    {
                        var p=a+l*2.2f*sign;
                        var q=path[next]+Side(next)*2.2f*sign;
                        Beam(p-Up,q-Up*6,.37f,.37f,girder);
                        Beam(q-Up,p-Up*6,.37f,.37f,girder);
                        Beam(p-Up*6,q-Up*6,.42f,.42f,Iron);
                    }
                }
                if (Tunnel(line,k))
                {
                    // Cover the grass strip and carry a continuous curb through the bore.
                    for (int sign=-1;sign<=1;sign+=2)
                    {
                        Beam(a+l*(sign*2.7f)-Up*.26f,b+r*(sign*2.7f)-Up*.26f,1.24f,.18f,0x484667);
                        Beam(a+l*(sign*2.18f)-Up*.12f,b+r*(sign*2.18f)-Up*.12f,.18f,.12f,Stone);
                        Beam(a+l*(sign*3.13f)+Up*1.24f,b+r*(sign*3.13f)+Up*1.24f,.08f,.1f,0xD29B6E);
                    }
                }
                if (i%12==0 && !Bridge(line,k) && !Tunnel(line,k))
                {
                    var post=a-l*3.4f;
                    Beam(post-Up*.7f,post+Up*.68f,.18f,.18f,Cream);
                    Beam(post+Up*.45f,post+Up*.57f,.19f,.19f,Red);
                }
            }
            Flush("Spoor en schragen");
        }

        void Vault(Vector3 a,Vector3 b,Vector3 l,Vector3 r,int index)
        {
            // The bore sits entirely over the track bed. Stone ribs frame the entrances.
            Vector3 Arch(Vector3 p,Vector3 side,int j)
            {
                if (j==0) return p-side*3.25f-Up*.6f;
                if (j==10) return p+side*3.25f-Up*.6f;
                float angle=(j-1)*Mathf.PI/8;
                return p-side*(3.25f*Mathf.Cos(angle))+Up*(3+3*Mathf.Sin(angle));
            }
            for (int j=0; j<10; j++)
            {
                var p=Arch(a,l,j);
                var q=Arch(a,l,j+1);
                Quad(p,q,Arch(b,r,j+1),Arch(b,r,j),index%4==0 ? 0x484667 : 0x292B46);
                if (index%4==0) Beam(p,q,.28f,.22f,Stone);
            }
            if (index%5==0) Beam(a+Up*5.56f-l*.55f,a+Up*5.56f+l*.55f,.34f,.19f,Cream);
            float ridge=14+3*Mathf.Sin(index*.21f);
            float next=14+3*Mathf.Sin((index+1)*.21f);
            for (int sign=-1;sign<=1;sign+=2)
            {
                var edge=a+l*sign*16-Up*2;
                var end=b+r*sign*16-Up*2;
                var top=a+Up*ridge+l*sign*4;
                var tip=b+Up*next+r*sign*4;
                Quad(edge,top,tip,end,Stone);
                Quad(top,a+Up*ridge,b+Up*next,tip,a.y>119 ? Snow : Stone);
            }
            bool front=!Tunnel(0,(index-.5f)/Samples);
            bool back=!Tunnel(0,(index+1.5f)/Samples);
            if (!front && !back) return;
            Vector3 origin=front ? a : b;
            Vector3 side=front ? l : r;
            var outward=(front ? a-b : b-a).normalized;
            // Nest the stone portal in the same stepped rock clusters as the campaign.
            if (props)
            {
                bool snow=origin.y>119;
                for (int sign=-1;sign<=1;sign+=2)
                {
                    Vector3 foot=origin+side*sign*9.7f-outward*.6f-Up*1.2f;
                    props.Place("crags",root,foot,sign*12,1.58f);
                    props.Place(snow ? "snowRock" : "granite",root,foot+outward*3+Up*.65f,sign*39,2.4f);
                    props.Place(snow ? "snowPine" : "fir",root,foot+side*sign*4+outward*4+Up*.6f,19,1.65f);
                }
            }
            // Project the cap and keystone beyond the dark face, leaving the bore clear.
            Vector3 lip=origin+Vector3.ProjectOnPlane(outward,Up).normalized*.7f;
            Vector3 lintel=lip+Up*7.16f;
            Beam(lintel-side*5.58f,lintel+side*5.58f,1.56f,.48f,0x906959);
            Beam(lintel-side*5.86f+Up*.36f,lintel+side*5.86f+Up*.36f,1.76f,.24f,origin.y>119 ? Snow : Sand);
            Beam(lip+Up*5.84f,lip+Up*6.92f,1.12f,1.12f,Cream);
            for (int sign=-1;sign<=1;sign+=2)
            {
                Vector3 support=lip+side*(sign*4.68f);
                Beam(support+Up*4.45f,support+Up*6.94f,1.08f,1.08f,0xAC7F75);
                Vector3 light=support+outward*.75f;
                Beam(light+Up*4.96f,light+Up*5.58f,.39f,.39f,Cream);
                Beam(light+Up*5.58f,light+Up*5.74f,.54f,.54f,Iron);
                Beam(light+Up*4.8f,light+Up*4.96f,.54f,.54f,Iron);
            }
            // Cut the portal through a stepped face with individual sandstone voussoirs.
            for (int j=0;j<10;j++)
            {
                var p=Arch(origin,side,j);
                var q=Arch(origin,side,j+1);
                Vector3 Outer(int s)
                {
                    float d=Mathf.Abs(s-5);
                    float y=s==0 || s==10 ? -2 : Mathf.Lerp(front ? ridge : next,-2,Mathf.Max(0,d*3.2f-4)/12);
                    return origin+side*((s-5)*3.2f)+Up*y;
                }
                Quad(p,q,Outer(j+1),Outer(j),origin.y>119 ? Snow : 0x887C86);
                Beam(p+outward*.18f,q+outward*.18f,.73f,.78f,j%2==0 ? Sand : 0xD29B6E);
                if (j==0 || j==9)
                {
                    float sign=j==0 ? -1 : 1;
                    for (int row=0; row<6; row++)
                    {
                        Vector3 block=origin+side*sign*4.05f+Up*(row*.78f-.1f);
                        Beam(block,block+outward*1.25f,1.56f,.76f,row%2==0 ? 0x887C86 : 0xA08C83);
                    }
                    var cap=origin+side*sign*4.05f+Up*4.3f;
                    Beam(cap,cap+outward*1.41f,1.93f,.34f,Sand);
                }
            }
        }

        Transform Node(string name,Transform parent,Vector3 local)
        {
            var node=new GameObject(name).transform;
            node.SetParent(parent,false);
            node.localPosition=local;
            return node;
        }

        Vector3 At(float x,float y,float z) => station.TransformPoint(x,y,z)-Offset;
        void Block(float x,float y,float z,float w,float h,float length,int tint)
        {
            Beam(At(x,y,z-length/2),At(x,y,z+length/2),w,h,tint);
        }

        TextMesh Sign(string title,Vector3 position,float scale)
        {
            var label=Node(title,station,position);
            label.localRotation=Quaternion.Euler(0,90,0);
            var text=label.gameObject.AddComponent<TextMesh>();
            text.anchor=TextAnchor.MiddleCenter;
            text.fontSize=64;
            text.characterSize=scale;
            text.color=new Color32(255,235,184,255);
            text.text=title;
            return text;
        }

        // Local +X is the platform side. Reserve the boarding strip and the open
        // work areas at both ends on every platform, including the two forks.
        void DressStop(int i)
        {
            void Deck(string key, float x, float z, float yaw = -90) =>
                props.Place(key,station,new Vector3(x,.73f,z),yaw,1);
            void Yard(string key, float x, float z, float yaw, float size = 1) =>
                props.Place(key,station,new Vector3(x,-.32f,z),yaw,size);

            Deck("lamp",8.7f,-22);
            Deck("lamp",8.7f,22);
            Deck("timetable",8.4f,9);
            Deck("bench",7.6f,-15);
            Deck("bin",7.8f,-13.3f);
            switch (i)
            {
                case 0: // Baaihaven: freight at one end, ticket office at the other
                    Deck("booth",7.8f,16);
                    Deck("cart",6.5f,18.3f,-68);
                    Deck("barrels",8,-19);
                    Deck("crate",6.4f,-21,-104);
                    Yard("crane",-13,-9,0);
                    Yard("barrels",-9,-6,26);
                    Yard("crate",-11,-4,-12);
                    Yard("tower",14,15,-90);
                    Yard("willow",15,-14,18,1.3f);
                    Yard("birch",16,-19,76,1.25f);
                    Yard("bush",13,-12,32,1.5f);
                    Yard("flowers",12,-13,15,1.6f);
                    Yard("oak",-12,15,32,1.4f);
                    Yard("bush",-13.6f,16.3f,56,1.4f);
                    Yard("flowers",-11,16.9f,12,1.3f);
                    Yard("granite",-15,24,48,1.2f);
                    Yard("bush",-14,22,32,1.55f);
                    Yard("barrels",-10,12,26);
                    Yard("cart",-8,14,150);
                    props.Place("boat",root,At(66,-5,9),-8,1.5f);
                    break;
                case 1: // Duinlicht
                    props.Place("coffeeStand",station,HighlandJob.PotStand,-90,.75f);
                    Deck("shelter",7.6f,16);
                    Deck("planter",7.9f,19);
                    Deck("sacks",7.8f,-20);
                    Deck("wheelbarrow",6.6f,-18,-55);
                    Yard("mill",-11,6,104,1.35f);
                    Yard("oak",-15,-10,28,1.4f);
                    Yard("blossom",-12,-8,32);
                    Yard("flowers",-11,-7,15,1.4f);
                    break;
                case 2: // Dennenbeek
                    Deck("cart",7.1f,-20,-123);
                    Deck("bench",7.6f,16);
                    Deck("planter",7.7f,18);
                    Yard("cabin",-12,-6,90,1.3f);
                    Yard("log",-8,-1,88);
                    Yard("log",-9.2f,-1,94);
                    Yard("birch",-10,-12,28,1.4f);
                    Yard("fir",-15,5,50,1.5f);
                    Yard("fir",-12,9,92,1.1f);
                    Yard("log",12,15,8);
                    break;
                case 3: // Arendskam
                    Deck("shelter",7.6f,17);
                    Deck("crate",7.6f,-20);
                    Yard("ruin",-12,5,110,1.25f);
                    Yard("granite",-9,11,45,1.7f);
                    Yard("pine",-12,-3,31);
                    Yard("granite",-9,-5,18);
                    Yard("tower",13,-15,180);
                    break;
                case 4: // Wolkenpas
                    Deck("winterShelter",7.6f,16);
                    Deck("drift",8.3f,19.7f);
                    Deck("drift",8.6f,-19);
                    Yard("frostFir",-12,6,24,1.45f);
                    Yard("snowPine",-9,9,0);
                    Yard("snowRock",-10,4,36,1.7f);
                    Yard("drift",-9,2,18,1.5f);
                    Yard("snowPine",13,-15,17,1.5f);
                    Yard("frostFir",15,13,35);
                    break;
                case 5: // Koperklif
                    Deck("ore",7.5f,15,5);
                    Deck("ore",7.5f,17,0);
                    Deck("pipes",7.7f,-20);
                    Yard("hoist",-12,4,0,1.85f);
                    Yard("ore",-8,6,14);
                    Yard("boulder",-14,9,28,1.5f);
                    Yard("spire",-14,-10,13,1.5f);
                    Yard("cactus",-10,-7,60);
                    Yard("agave",-9,-8,5);
                    break;
                case 6: // Spiegelmeer
                    Deck("planter",7.4f,-20);
                    Deck("bench",7.6f,15);
                    Deck("planter",7.6f,17);
                    Yard("willow",-13,-13,70,1.55f);
                    Yard("willow",-14,10,140);
                    Yard("blossom",-12,12,16,1.2f);
                    Yard("cottage",14,14,-90,.68f);
                    break;
            }
        }

        internal Transform Station(int i,Vector3 point,Vector3 forward)
        {
            var stop=Stops[i];
            station=Node(stop.name,root,point);
            station.localRotation=Quaternion.LookRotation(forward);
            int roof=i switch { 0 or 1 => Red, 2 => Pine, 4 => Snow, 5 => 0xB9553D, _ => Iron };
            Platform();
            string building = i switch {
                0 => "harbour", 2 => "forest", 3 => "ridge", 4 => "summit", _ => "station"
            };
            // Kit floor is 1.05 above the foundation. Match the .73 platform top.
            if (props && props.stationSign && props.Place(building,station,new Vector3(9.55f,-.32f,0),-90,1))
            {
                Flush(stop.name,true);
                DressStop(i);
                Board(new Vector3(4.8f,.73f,-18),1.35f).Text=stop.name;
            }
            else
            {
                Block(8,2.52f,0,3,3.58f,11,i==5?Sand:0xF5D6A3);
                Flush(stop.name,true);
                Block(8,5.08f,0,.18f,.23f,13,roof);
                for (int side=-1;side<=1;side+=2)
                {
                    float e=8+side*2.72f;
                    Quad(At(e,4.2f,-6.5f),At(e,4.2f,6.5f),At(8,5.2f,6.5f),At(8,5.2f,-6.5f),roof);
                    Face(At(5.28f,4.2f,6.5f*side),At(10.72f,4.2f,6.5f*side),At(8,5.2f,6.5f*side),Wood);
                    Block(6.43f,2.28f,side*3.5f,.2f,1.42f,1.66f,Iron);
                    Block(6.31f,2.28f,side*3.5f,.07f,1.17f,1.43f,Cream);
                    Block(6.26f,2.28f,side*3.5f,.06f,1.23f,.08f,Wood);
                    Block(5.5f,2.47f,side*5.45f,.23f,3.51f,.23f,Wood);
                    Block(5.5f,2.47f,side*19,.14f,3.51f,.14f,Iron);
                    Block(5.5f,4.28f,side*19,.5f,.7f,.5f,Cream);
                    Cone(At(5.5f,4.65f,side*19),.54f,.43f,Iron);
                }
                Block(6.4f,1.93f,0,.28f,2.4f,1.65f,Wood);
                Block(5.25f,3.66f,0,.24f,.89f,8,Iron);
                Sign(stop.name,new Vector3(5.1f,3.65f,0),.087f);
                if (i==1 || i==0)
                {
                    for (int j=0;j<4;j++) Block(9,2.2f+j*3,-17,3.6f-j*.31f,3,3.6f-j*.31f,j%2==0?Snow:Red);
                    Block(9,13.4f,-17,2,1.8f,2,Cream);
                    Cone(At(9,14.4f,-17),2.3f,2,Iron);
                }
                if (i==3 || i==5)
                {
                    for (int side=-1;side<=1;side+=2)
                    {
                        Beam(At(8,0,15+side*3),At(8,12,15-side*1.5f),.45f,.45f,Wood);
                        Block(8,10+side,15,2,.4f,6,Red);
                    }
                    Block(8,12,15,3,.52f,7,Wood);
                }
            }
            if (i is 0 or 6)
            {
                // A luggage bay with a contrasting inset and striped corners.
                const float x = HighlandJob.BayX, z = HighlandJob.BayZ;
                Block(x,.744f,z,3,.016f,3,Iron);
                for (int side=-1; side<=1; side+=2)
                {
                    Block(x+side*1.41f,.76f,z,.18f,.016f,3,Gold);
                    Block(x,.76f,z+side*1.41f,2.64f,.016f,.18f,Gold);
                    for (int j=-1;j<=1;j++)
                        Block(x+side*1.41f,.771f,z+j*.44f,.18f,.01f,.22f,Cream);
                }
                Block(x,.76f,z,.85f,.016f,.56f,Gold);
                Block(x,.76f,z+.32f,.34f,.016f,.16f,Gold);
                for (int side=-1; side<=1; side+=2)
                    Block(x+side*.25f,.773f,z,.06f,.01f,.56f,Iron);
            }
            Flush("Stationsgebouw");
            var spawn=Node("Instappen",station,new Vector3(3.55f,1.15f,-1));
            spawn.localRotation=Quaternion.Euler(0,-90,0);
            return spawn;
        }

        void Platform()
        {
            const float edge=1.55f, back=9.55f, end=24.5f, top=.73f, ground=-.32f;
            const int paving=0xC9B0B5, curb=0xDEC6C4;
            int[] tones = { paving, 0xC5ACB1, 0xCCB4B8, 0xD0B8BB };
            Block(5.55f,.01f,0,8,1.24f,49,Stone);
            Block(1.87f,.68f,0,.64f,.1f,49,curb);
            Block(1.95f,.74f,0,.20f,.02f,49,Gold);
            Block(9.43f,.68f,0,.24f,.1f,49,curb);
            Block(5.55f,.633f,0,7.36f,.006f,49,0xB0979B);
            for (int row=0; row<24; row++)
            for (int column=0; column<5; column++)
            {
                float length = 2*end/24, width = (back-edge-.88f)/5;
                float x = edge+.64f+(column+.5f)*width;
                float z = -end+(row+.5f)*length;
                Block(x,.685f,z,width-.022f,.09f,length-.022f,tones[(row*7+column*3+row/3)%tones.Length]);
            }

            // End ramps give a direct walking route up from the shoulder on
            // both approaches, outside the boarding strip and the jobs.
            foreach (int side in new[] { -1, 1 })
            {
                const float left=3.02f, right=7.82f, run=4.2f;
                float near=end*side, far=(end+run)*side;
                Vector3 a=At(left,top,near), b=At(right,top,near);
                Vector3 c=At(right,ground,far), d=At(left,ground,far);
                if (side > 0) Quad(a,d,c,b,paving);
                else Quad(a,b,c,d,paving);
                Face(a,At(left,ground,near),d,Stone);
                Face(b,c,At(right,ground,near),Stone);
                for (int edgeIndex=0; edgeIndex<2; edgeIndex++)
                {
                    float x=edgeIndex==0 ? left+.15f : right-.15f;
                    Beam(At(x,top+.035f,near),At(x,ground+.035f,far),.18f,.07f,curb);
                }
            }
        }

        // Draai een profiel om Y (voet en steel) of Z (as en handvat).
        // Alle ringen delen de stationskleuren en worden per bewegend deel gebundeld.
        void TurnedPart(Vector3 centre, bool horizontal, int sides, params (float at,float radius,int tint)[] profile)
        {
            Vector3 axis = horizontal ? Vector3.forward : Up;
            Vector3 across = horizontal ? Up : Vector3.back;
            Vector3 Radial(int i)
            {
                float a=(i+.5f)*2*Mathf.PI/sides;
                return Vector3.right*Mathf.Cos(a)+across*Mathf.Sin(a);
            }
            for (int i=0;i<sides;i++)
            {
                var a=Radial(i);
                var b=Radial(i+1);
                var bottom=centre+axis*profile[0].at;
                var top=centre+axis*profile[^1].at;
                Face(bottom,bottom+b*profile[0].radius,bottom+a*profile[0].radius,profile[0].tint);
                Face(top,top+a*profile[^1].radius,top+b*profile[^1].radius,profile[^1].tint);
                for (int j=1;j<profile.Length;j++)
                {
                    var p=profile[j-1];
                    var q=profile[j];
                    var from=centre+axis*p.at;
                    var to=centre+axis*q.at;
                    Quad(from+a*p.radius,from+b*p.radius,to+b*q.radius,to+a*q.radius,p.tint);
                }
            }
        }

        void SwitchStand(Transform pivot, Transform lever)
        {
            const int navy=0x292845, enamel=0x565684, brass=0xE29832, cherry=0xE94A39;
            // Gietijzeren sokkel met messing bies, vier ankerbouten en een gedeelde as.
            TurnedPart(Vector3.zero,false,12,
                (-.63f,.35f,navy),(-.565f,.35f,Iron),(-.535f,.32f,enamel),(-.535f,.253f,brass),
                (-.505f,.253f,Gold),(-.49f,.236f,Iron),(-.436f,.205f,enamel),(-.243f,.17f,Iron),
                (-.21f,.206f,Gold),(-.171f,.206f,Cream),(-.151f,.185f,Iron));
            for (int x=-1;x<=1;x+=2)
                for (int z=-1;z<=1;z+=2)
                    TurnedPart(new Vector3(x*.196f,0,z*.196f),false,6,
                        (-.536f,.026f,brass),(-.511f,.026f,Gold),(-.506f,.021f,Cream));
            TurnedPart(Vector3.zero,true,20,
                (-.228f,.068f,Cream),(-.215f,.084f,brass),(-.194f,.084f,Iron),(-.194f,.126f,Gold),
                (-.168f,.152f,Iron),(-.085f,.152f,enamel),(-.069f,.135f,navy),(-.069f,.102f,navy),
                (.069f,.102f,navy),(.069f,.135f,enamel),(.085f,.152f,Iron),(.168f,.152f,Gold),
                (.194f,.126f,Iron),(.194f,.084f,brass),(.215f,.084f,Gold),(.228f,.068f,Cream));
            for (int side=-1;side<=1;side+=2)
                Beam(new Vector3(0,-.17f,side*.107f),new Vector3(0,0,side*.107f),.175f,.087f,Iron);
            Flush("Wisselvoet",parent:pivot);

            TurnedPart(Vector3.zero,false,12,
                (.055f,.065f,brass),(.145f,.065f,Gold),(.18f,.049f,enamel),(.427f,.039f,brass),
                (.443f,.059f,Gold),(.491f,.059f,Cream));
            TurnedPart(Up*.57f,true,16,
                (-.24f,.067f,Gold),(-.227f,.082f,Red),(-.201f,.103f,cherry),(-.165f,.103f,Gold),
                (-.14f,.103f,Red),(-.114f,.095f,cherry),(.114f,.095f,Red),(.14f,.103f,Gold),
                (.165f,.103f,cherry),(.201f,.103f,Red),(.227f,.082f,Gold),(.24f,.067f,Cream));
            Flush("Wisselgreep",parent:lever);
        }

        /// <summary>Het stationsbord uit de kit (ronde bordletters, leesbaar vanaf het perron) op deze plek.</summary>
        StationSign Board(Vector3 position,float scale,float yaw=-90)
        {
            // Strip the original FBX collision before activating the sign at map scale.
            bool active=station.gameObject.activeSelf;
            station.gameObject.SetActive(false);
            var sign=Object.Instantiate(props.stationSign,station,false);
            foreach (var original in sign.GetComponentsInChildren<MeshCollider>(true))
            {
                original.enabled=false;
                Object.Destroy(original);
            }
            for (int side=-1;side<=1;side+=2)
            {
                var post=sign.AddComponent<BoxCollider>();
                post.center=new Vector3(side*1.3f,1.1f,0);
                post.size=new Vector3(.21f,2.2f,.21f);
            }
            var board=sign.AddComponent<BoxCollider>();
            board.center=new Vector3(0,1.48f,0);
            board.size=new Vector3(2.4f,.66f,.13f);
            sign.transform.localPosition=position;
            sign.transform.localRotation=Quaternion.Euler(0,yaw,0);
            sign.transform.localScale=Vector3.one*scale;
            station.gameObject.SetActive(active);
            return sign.GetComponentInChildren<StationSign>();
        }

        /// <summary>Wisselhendel met een bord dat de gekozen bestemming toont (null zonder kitbord).</summary>
        internal StationSign Lever(int bit,List<(BoxCollider,Transform,int)> controls)
        {
            var handle=Node("Wissel",station,new Vector3(3.45f,1.36f,7));
            var hit=handle.gameObject.AddComponent<BoxCollider>();
            hit.center=Up*.29f;
            hit.size=new Vector3(.72f,.78f,.52f);
            var lever=Node("Hendel",handle,Vector3.zero);
            SwitchStand(handle,lever);
            controls.Add((hit,lever,bit));
            if (!props || !props.stationSign) return null;
            // Naast de hendel en leesbaar vanaf het perron (+X), zodat het bord de hendel niet afschermt.
            var sign=Board(new Vector3(3.9f,.73f,9.2f),.9f,90);
            sign.ShowIcon=false;
            return sign;
        }
    }
}
