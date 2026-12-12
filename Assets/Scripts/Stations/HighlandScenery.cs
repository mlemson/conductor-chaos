using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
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
        readonly Material material;
        readonly System.Random random = new(283);
        readonly bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
        readonly Vector3 sun = new Vector3(.43f,.85f,-.35f).normalized;
        Transform station;
        readonly HighlandProps props = Resources.Load<HighlandProps>("HighlandProps");

        internal HighlandScenery(Transform parent)
        {
            root = parent;
            material = new Material(Resources.Load<Shader>("Highland"));
        }

        internal void Dispose()
        {
            foreach (var mesh in owned) Object.Destroy(mesh);
            Object.Destroy(material);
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
        void Flush(string name, bool solid=false)
        {
            if (vertices.Count==0) return;
            var mesh = new Mesh { name=name, indexFormat=vertices.Count>65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            owned.Add(mesh);
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(indices,0);
            var part = new GameObject(name);
            part.transform.SetParent(root,false);
            part.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=material;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            if (solid) part.AddComponent<MeshCollider>().sharedMesh=mesh;
            vertices.Clear();
            indices.Clear();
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
            Terrain();
            for (int line=0; line<Lines.Length; line++)
            {
                var path=Lines[line];
                for (int start=0; start<path.Length-1; start+=Samples)
                    Span(line,path,start);
            }
        }

        const int Grid=4, Half=320, Size=2*Half+1;
        // The rim coincides with shared 32 m patch edges, including coarse tiles.
        const int LakeX=320, LakeZ=240, LakeHalfDepth=208, WaterLevel=82;
        static float BankDistance(float x,float z) =>
            Mathf.Min(LakeX-Mathf.Abs(x),LakeHalfDepth-Mathf.Abs(z-LakeZ));

        struct Ground
        {
            internal float distance, rail, gap, side, portal, platform;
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
            float wave = 15*Mathf.Sin(x*.021f+z*.014f)+9*Mathf.Sin(z*.037f-x*.009f)+4*Mathf.Cos(x*.069f+z*.057f);
            float north=Mathf.SmoothStep(0,1,(z+655)/1340f);
            float hills=12+136*north+wave;
            float radius = Mathf.Sqrt(x*x+z*z);
            if (radius>1070) hills+=Mathf.SmoothStep(0,1,(radius-1070)/145f)*(80+wave*2);
            if (z<-550 && x>-640 && x<720) hills=-10+wave*.3f;
            float bank = BankDistance(x,z);
            hills = Mathf.Lerp(hills,61+wave*.42f,Mathf.SmoothStep(0,1,(bank-34)/52));
            float land=cell.rail-Mathf.Lerp(.43f,.32f,cell.platform);
            float width=6+14*cell.platform;
            float shelf=Mathf.SmoothStep(0,1,(cell.distance-width)/16);
            float far=Mathf.SmoothStep(0,1,(cell.distance-24)/65);
            float canyon=Mathf.SmoothStep(0,1,(z+435)/190)*Mathf.SmoothStep(0,1,(Mathf.Abs(x)-525)/155);
            float pass=Mathf.SmoothStep(0,1,(z-495)/145);
            float steep=Mathf.Max(canyon,pass)*(1-cell.platform);
            float drop=Mathf.Min(land+9,66+wave*.4f);
            float shoulder=cell.side>0 ? -drop : 19+wave*.57f;
            float rim=Mathf.Lerp(hills,land+shoulder,steep*(1-far));
            rim=Mathf.Lerp(rim,land+23+wave*.38f,cell.portal*(1-far));
            float profile=Mathf.Lerp(land,rim,shelf);
            float basin=Mathf.Min(-6,land-26);
            float bridge=Mathf.SmoothStep(0,1,(cell.distance-12)/67);
            float height = Mathf.Lerp(profile,basin,cell.gap*(1-bridge));
            // Close the entire shoreline, even where a viaduct cuts through it.
            if (Mathf.Abs(bank)<64)
            {
                float lip = WaterLevel+1.4f+Mathf.Max(0,wave*.36f);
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
            if (cell.clearing || cell.station || cell.gap > 0 || cell.tunnel || cell.portal > 0 ||
                cell.distance < 5 || cell.distance > 76 || p.y < .1f) return;
            bool lake = BankDistance(p.x,p.z) >= 0;
            if (lake && p.y < 82) return;
            bool dry = p.x < -560 && p.z > 40;
            bool snow = p.y > 132;
            bool verge = cell.distance < 10;
            bool bank = lake ? p.y < 82.5f : p.y < .6f;
            float cover = Mathf.PerlinNoise(50+p.x*.018f,50+p.z*.018f);
            float density = verge ? .62f : Mathf.Lerp(.05f,.64f,cover);
            if (!verge && (dry || p.z < -550)) density *= .52f;
            if (random.NextDouble() > density || slope > 3) return;

            int roll = random.Next(100);
            string key;
            if (bank) key = "reeds";
            else if (verge || slope > 1.6f)
            {
                if (snow) key = slope < .6f && roll < 45 ? "drift" : "snowRock";
                else if (dry) key = slope < .6f && roll < 56 ? "agave" : "boulder";
                else if (slope > .7f) key = "rock";
                else key = roll < 24 ? "flowers" : roll < 43 ? "blossom" : roll < 70 ? "bush" : "rock";
            }
            else if (dry) key = roll < 18 ? "spire" : roll < 52 ? "cactus" : "boulder";
            else if (snow) key = roll < 34 ? "snowRock" : roll < 74 ? "snowPine" : "frostFir";
            else if (lake && p.y < 86) key = roll < 60 ? "willow" : "birch";
            else if (p.y > 95) key = roll < 40 ? "granite" : roll < 80 ? "pine" : "fir";
            else if (p.x > 600) key = roll < 15 ? "log" : roll < 30 ? "birch" : roll < 64 ? "pine" : "fir";
            else key = roll < 25 ? "birch" : roll < 60 ? "oak" : roll < 80 ? "pine" : "granite";

            float scale = .8f + (float)random.NextDouble()*.55f;
            if (key == "spire" || (!verge && (key == "granite" || key == "boulder"))) scale *= 1.65f;
            float sink = Mathf.Min(.32f,slope*.18f);
            if (props && props.Place(key,root,p-Up*sink,random.Next(360),scale)) return;
            Cone(p-Up*.5f,1.3f,verge ? 1.7f : 5,snow ? Snow : dry ? Sand : Pine,6);
        }

        // Find the actual waterline along a terrain grid edge below Spiegelmeer.
        void LakeLanding(Vector3[,] points)
        {
            if (!props) return;
            int x = Half+44/Grid;
            for (int z=Half+272/Grid; z>Half+188/Grid; z--)
            {
                Vector3 a=points[x,z], b=points[x,z-1];
                if (a.y<82 || b.y>=82) continue;
                var shore=Vector3.Lerp(a,b,Mathf.InverseLerp(a.y,b.y,82));
                props.Place("jetty",root,shore,180);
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
            Site(0,154,-92,4,-840,13);
            Art("mill",0,0,-38,1.55f);
            Art("cottage",7,4,-36);
            Art("oak",-7,-3,26,1.4f);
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

        void Terrain()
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
            const int tile=32;
            for (int i=0;i<Size-1;i+=tile)
            for (int j=0;j<Size-1;j+=tile)
            {
                // Use a coarse fan away from the railway. Keep the 4 m border shared
                // with adjacent tiles, including the ones with a detailed rail shelf.
                bool detailed=false;
                for (int u=i;u<=i+tile && !detailed;u+=4)
                    for (int v=j;v<=j+tile;v+=4)
                        if (cells[u,v].distance<78) { detailed=true; break; }
                if (!detailed)
                {
                    for (int u=i;u<i+tile;u+=8)
                    for (int v=j;v<j+tile;v+=8)
                    {
                        Vector3 centre=points[u+4,v+4];
                        int color=centre.y>142 ? Snow : centre.y>96 ? Stone : centre.y<2 ? Sand : Moss;
                        for (int k=0;k<8;k++)
                        {
                            Face(centre,points[u,v+k],points[u,v+k+1],color);
                            Face(centre,points[u+8,v+k+1],points[u+8,v+k],color);
                            Face(centre,points[u+k+1,v],points[u+k,v],color);
                            Face(centre,points[u+k,v+8],points[u+k+1,v+8],color);
                        }
                    }
                    Flush("Bergketen",true);
                    continue;
                }
                for (int x=i;x<i+tile;x++)
                for (int z=j;z<j+tile;z++)
                {
                    var p=points[x,z];
                    var cell=cells[x,z];
                    int tint=p.y>132 ? Snow : p.x<-560 && p.z>40 ? 0xD17B52 :
                        p.y<3 ? Sand : p.z>220 ? 0x7B985D : 0x94AB52;
                    if (cell.distance<3 || cell.tunnel) tint=0x96857B;
                    float slope=Mathf.Max(Mathf.Abs(p.y-points[x+1,z].y),Mathf.Abs(p.y-points[x,z+1].y));
                    if (slope>3 && cell.distance>5) tint=p.x<-560 ? 0x974D40 : p.y>86 ? 0x727793 : 0x906959;
                    Quad(p,points[x,z+1],points[x+1,z+1],points[x+1,z],tint);
                }
                Flush("Bergflank",true);
                for (int x=i;x<i+tile;x+=2)
                for (int z=j;z<j+tile;z+=2)
                {
                    int u=x+random.Next(2), v=z+random.Next(2);
                    var p=points[u,v];
                    float slope=Mathf.Max(Mathf.Abs(p.y-points[u+1,v].y),Mathf.Abs(p.y-points[u,v+1].y));
                    Vegetation(p,cells[u,v],slope);
                }
                Flush("Naaldbos");
            }
            Water(0,0,0,1300,1300);
            LakeLanding(points);
            Water(0,WaterLevel,LakeZ,LakeX,LakeHalfDepth);
            Flush("Meren");
        }

        void Water(float x,float y,float z,float w,float h)
        {
            Vector3 p=new(x,y,z), u=Vector3.right*w, v=Vector3.forward*h;
            const int strips=48;
            for (int i=0;i<strips;i++)
            for (int j=0;j<strips;j++)
            {
                var a=p+u*(2f*i/strips-1)+v*(2f*j/strips-1);
                var dx=u*(2f/strips);
                var dz=v*(2f/strips);
                Quad(a,a+dz,a+dx+dz,a+dx,0x3788AC);
            }
            for (int i=0;i<1200;i++)
            {
                Vector3 a=p+u*((float)random.NextDouble()*2-1)+v*((float)random.NextDouble()*2-1)+Up*.07f;
                Beam(a,a+Vector3.right*random.Next(2,10),.3f,.03f,0x83C2EB);
            }
        }

        void Span(int line,Vector3[] path,int start)
        {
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
                Quad(a-left*width-deck,b-right*width-deck,b+right*width-deck,a+left*width-deck,bridge ? Wood : 0x665966);
                if (bridge)
                {
                    for (int sign=-1;sign<=1;sign+=2)
                    {
                        Vector3 p=a+left*sign*2.35f, q=b+right*sign*2.35f;
                        Beam(p-Up*.62f,q-Up*.62f,.34f,1.05f,Red);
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
                    var p=a+l*(sign*.74f);
                    var q=b+r*(sign*.74f);
                    Beam(p-Up*.055f,q-Up*.055f,.104f,.11f,Iron);
                    Beam(p+Up*.004f,q+Up*.004f,.112f,.018f,0xC7D0F0);
                }
                int sleepers=Mathf.Max(1,Mathf.RoundToInt(Vector3.Distance(a,b)/.8f));
                for (int j=0;j<sleepers;j++)
                {
                    float t=(j+.5f)/sleepers;
                    Vector3 middle=Vector3.Lerp(a,b,t)-Up*.132f;
                    Vector3 across=Vector3.Lerp(l,r,t)*1.23f;
                    Beam(middle-across,middle+across,.23f,.096f,Wood);
                }
                if (Bridge(line,k) && i%6==0)
                {
                    Beam(a-Up*190,a-Up*1.1f,3.8f,3,Stone);
                    Beam(a-l*2.62f-Up*1.38f,a+l*2.62f-Up*1.38f,2,1.05f,Sand);
                    int next=Mathf.Min(i+6,path.Length-1);
                    for (int sign=-1;sign<=1;sign+=2)
                    {
                        var p=a+l*2.2f*sign;
                        var q=path[next]+Side(next)*2.2f*sign;
                        Beam(p-Up,q-Up*6,.37f,.37f,Red);
                        Beam(q-Up,p-Up*6,.37f,.37f,Red);
                        Beam(p-Up*6,q-Up*6,.42f,.42f,Iron);
                    }
                }
                if (i%6==0 && !Bridge(line,k) && !Tunnel(line,k))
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
                Quad(p,q,Outer(j+1),Outer(j),Stone);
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

        // Local +X is the platform side. Reserve the boarding strip and the three
        // job positions (z = -11, 0, 11) on every platform, including the two forks.
        void DressStop(int i)
        {
            void Deck(string key, float x, float z, float yaw = -90) =>
                props.Place(key,station,new Vector3(x,.73f,z),yaw,1,true);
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
                    break;
                case 1: // Duinlicht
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
                    Yard("cabin",14,14,-90);
                    break;
            }
        }

        internal Transform Station(int i,Vector3 point,Vector3 forward,List<(BoxCollider,Transform,int)> controls)
        {
            var stop=Stops[i];
            station=Node(stop.name,root,point);
            station.localRotation=Quaternion.LookRotation(forward);
            int roof=i switch { 0 or 1 => Red, 2 => Pine, 4 => Snow, 5 => 0xB9553D, _ => Iron };
            Block(5.55f,.01f,0,8,1.24f,49,Stone);
            Block(5.55f,.68f,0,8,.1f,49,0xDEC6C4);
            Block(1.95f,.74f,0,.2f,.02f,49,Gold);
            string building = i switch {
                0 => "harbour", 2 => "forest", 3 => "ridge", 4 => "summit", _ => "station"
            };
            // Kit floor is 1.05 above the foundation. Match the .73 platform top.
            if (props && props.stationSign && props.Place(building,station,new Vector3(9.55f,-.32f,0),-90,1,true))
            {
                Flush(stop.name,true);
                DressStop(i);
                var sign=Object.Instantiate(props.stationSign,station,false);
                sign.transform.localPosition=new Vector3(4.8f,.73f,-18);
                sign.transform.localRotation=Quaternion.Euler(0,-90,0);
                sign.transform.localScale=Vector3.one*1.35f;
                sign.GetComponentInChildren<StationSign>().Text=stop.name;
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
            // The three brass grips on each platform mark the optional job.
            for (int j=0;j<3;j++)
            {
                float z=(j-1)*11;
                float x=j==1 ? 5.2f : 6;
                if (i==0)
                {
                    Block(x,1.03f,z,.86f,.6f,.87f,Wood);
                    Block(x,1.32f,z,.96f,.09f,.95f,Sand);
                    Cone(At(x,1.37f,z),.41f,.68f,0xE2B36B,8);
                    Block(x,1.85f,z,.24f,.09f,.24f,Red);
                }
                else if (i==2)
                {
                    for (int h=0;h<3;h++)
                    {
                        float length=1.3f-h*.23f;
                        Block(x+.42f, .9f+h*.33f,z,1.4f,.31f,length,Wood);
                        Block(x-.29f,.9f+h*.33f,z,.04f,.27f,length-.06f,Sand);
                    }
                }
                else if (i==5)
                {
                    Block(x,1.15f,z,.84f,.85f,.85f,Wood);
                    for (int end=-1;end<=1;end+=2)
                        Block(x,1.17f,z+end*.32f,.92f,.9f,.09f,Iron);
                    for (int rock=-1;rock<=1;rock++)
                        Cone(At(x,1.56f,z+rock*.21f),.19f,.32f,Stone,5);
                }
                else if (i==4)
                {
                    for (int end=-1;end<=1;end+=2) Block(x,1.5f,z+.45f*end,.16f,1.55f,.15f,Wood);
                    Block(x,2.23f,z,.21f,.15f,1.16f,Wood);
                    Cone(At(x,1.55f,z),.39f,.66f,Gold,9);
                    Block(x,1.48f,z,.14f,.22f,.13f,Iron);
                }
                else
                {
                    Block(x,1.11f,z,.16f,.76f,.16f,Iron);
                    Block(x,1.42f,z,.53f,.12f,.53f,Wood);
                    Block(x,1.71f,z,.4f,.51f,.4f,i==3 ? 0x56B479 : Cream);
                    Cone(At(x,1.98f,z),.49f,.31f,Iron);
                }
                Block(x-.43f,1.57f,z,.13f,.19f,.27f,0x449559);
                var target=Node(stop.job,station,new Vector3(x-.54f,1.57f,z));
                var collider=target.gameObject.AddComponent<BoxCollider>();
                collider.size=new Vector3(.65f,.56f,.65f);
                var marker=Node("Opdracht",target,Vector3.zero);
                Marker(marker,Gold,new Vector3(.24f,.29f,.34f));
                controls.Add((collider,marker,i*3+j));
            }
            Flush("Stationsgebouw");
            var spawn=Node("Instappen",station,new Vector3(3.55f,1.15f,-1));
            spawn.localRotation=Quaternion.Euler(0,-90,0);
            return spawn;
        }

        void Marker(Transform target,int tint,Vector3 size)
        {
            var box=GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.GetComponent<Collider>().enabled=false;
            box.transform.SetParent(target,false);
            box.transform.localScale=size;
            var renderer=box.GetComponent<MeshRenderer>();
            var mesh=Object.Instantiate(box.GetComponent<MeshFilter>().sharedMesh);
            owned.Add(mesh);
            Color color=new Color32((byte)(tint>>16),(byte)(tint>>8),(byte)tint,255);
            var colors=new Color[mesh.vertexCount];
            System.Array.Fill(colors,linear ? color.linear : color);
            mesh.colors=colors;
            box.GetComponent<MeshFilter>().sharedMesh=mesh;
            renderer.sharedMaterial=material;
        }

        internal TextMesh Lever(int bit,List<(BoxCollider,Transform,int)> controls)
        {
            Block(3.45f,1.04f,7,.6f,.63f,.6f,Iron);
            Block(4,2.35f,7,.24f,.56f,3.65f,Iron);
            Block(4,1.45f,7,.14f,1.3f,.14f,Iron);
            Flush("Wissel");
            var handle=Node("Wissel",station,new Vector3(3.45f,1.36f,7));
            var hit=handle.gameObject.AddComponent<BoxCollider>();
            hit.center=Up*.29f;
            hit.size=new Vector3(.72f,.78f,.52f);
            var lever=Node("Hendel",handle,Vector3.zero);
            Marker(Node("Steel",lever,Up*.28f),Iron,new Vector3(.09f,.56f,.09f));
            Marker(Node("Knop",lever,Up*.57f),Red,new Vector3(.23f,.24f,.37f));
            controls.Add((hit,lever,bit));
            return Sign("Wissel",new Vector3(3.85f,2.35f,7),.051f);
        }
    }
}
