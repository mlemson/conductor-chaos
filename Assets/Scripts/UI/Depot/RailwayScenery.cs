using System.Collections.Generic;
using UnityEngine;
using static ConductorChaos.UI.Depot.ModelRailway;

namespace ConductorChaos.UI.Depot
{
    // Dimensions in map units. Palette ramps from Docs/References/palette.json.
    internal sealed class RailwayScenery
    {
        const int Wood = 0x814C32, Beam = 0x593323, Gold = 0xF6BC33, Red = 0xDA523F, Cream = 0xFDEEDC;
        const int Slate = 0x34465C, Steel = 0x81878C, Glass = 0x83C2EB, Pine = 0x395251, Snow = 0xFDF2EB;
        const int Meadow = 0xADBC4A, Moss = 0x6B7F38, Rock = 0x8187B4, Sand = 0xFBB76B, Rust = 0xA54C49;
        readonly List<Vector3> vertices = new();
        readonly List<Color32> colors = new();
        readonly Dictionary<int, Color> palette = new();
        readonly System.Random random = new(281);
        static readonly Vector3 Up = Vector3.up;
        static readonly Vector3 Sun = new Vector3(-.5f, .84f, -.3f).normalized;
        internal static readonly Vector3 Hub = new(-283, 62, -165);

        internal Mesh Finish()
        {
            Mesh mesh = new() { name = "Model railway", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            int[] indices = new int[vertices.Count];
            for (int i = 0; i < indices.Length; i++) indices[i] = i;
            mesh.SetTriangles(indices, 0);
            vertices.Clear();
            colors.Clear();
            return mesh;
        }

        void Face(Vector3 a, Vector3 b, Vector3 c, int tint, float light = 1)
        {
            if (!palette.TryGetValue(tint, out Color color))
            {
                color = new Color((tint >> 16) / 255f, (tint >> 8 & 255) / 255f, (tint & 255) / 255f);
                if (QualitySettings.activeColorSpace == ColorSpace.Linear) color = color.linear;
                palette.Add(tint, color);
            }
            Vector3 n = Vector3.Cross(b-a, c-a).normalized;
            float sun = Mathf.Clamp01(Vector3.Dot(n, Sun));
            Color32 shaded = color * Color.Lerp(new Color(.49f,.52f,.68f), new Color(1.09f,1.05f,.97f), sun) * light;
            vertices.Add(a); vertices.Add(b); vertices.Add(c);
            colors.Add(shaded); colors.Add(shaded); colors.Add(shaded);
        }
        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, int color)
        {
            Face(a,b,c,color);
            Face(a,c,d,color);
        }
        void Block(Vector3 p, float w, float h, float depth, int color, float yaw = 0)
        {
            float t = yaw * Mathf.Deg2Rad;
            Vector3 x = Point(Mathf.Cos(t), Mathf.Sin(t)) * (w*.5f), z = Vector3.Cross(x.normalized, Up) * (depth*.5f);
            Vector3 a = p-x-z, b = p-x+z, c = p+x+z, d = p+x-z, u = Up*h;
            Quad(a+u,b+u,c+u,d+u,color);
            Quad(a,b,b+u,a+u,color); Quad(b,c,c+u,b+u,color);
            Quad(c,d,d+u,c+u,color); Quad(d,a,a+u,d+u,color);
            Quad(d,c,b,a,color);
        }
        void Bar(Vector3 a, Vector3 b, float w, float h, int color)
        {
            var v = b-a;
            Block((a+b)*.5f,v.magnitude,h,w,color,Mathf.Atan2(v.z,v.x)*Mathf.Rad2Deg);
        }
        // Continuous edges follow the bends without overlapping coplanar box tops.
        void Strip(Vector3 a, Vector3 b, Vector3 l, Vector3 r, float width, float height, float rise, int color)
        {
            var u = Up*rise;
            var p = a-l*width+Up*height; var q = a+l*width+Up*height;
            var s = b-r*width+Up*height; var t = b+r*width+Up*height;
            Quad(p+u,q+u,t+u,s+u,color);
            Quad(p,p+u,s+u,s,color);
            Quad(t,t+u,q+u,q,color);
        }
        void Ring(Vector3 p, float radius, float top, float height, int color, int sides = 7, float depth = 1)
        {
            Vector3 q = p+Up*height;
            for (int i = 0; i < sides; i++)
            {
                Vector3 a = Axis(i), b = Axis(i+1);
                Vector3 low = p+a*radius, high = q+a*top;
                Face(low,high,p+b*radius,color);
                if (top > 0) { Face(high,q+b*top,p+b*radius,color); Face(q,q+b*top,high,color); }
            }
            Vector3 Axis(int i)
            {
                float angle = 2*Mathf.PI*(i%sides)/sides;
                return Point(Mathf.Cos(angle),depth*Mathf.Sin(angle));
            }
        }

        static float Bank(float x, float z) => Mathf.Abs(x - 106 - 65*Mathf.Sin((z+34)*.007f)) - 32;
        static int Biome(float x, float z)
        {
            float edge = z + 33*Mathf.Cos(x*.016f);
            if (x < -107 && edge > -62) return Sand;
            if (edge > 66 && x > 156) return 0xC7D0F0;
            if (edge > -99 && x < 166) return Moss;
            if (x > 267) return 0x9A8548;
            return Meadow;
        }

        internal void Landscape(ModelRailway.Track track)
        {
            Block(Up*-66,1152,25,1040,Beam);
            for (int i = -6; i <= 6; i++) Block(new Vector3(0,-40,i*84),1152,12,82,i%2 == 0 ? 0xA56945 : Wood);
            Block(Up*-27,1110,8,796,0x6B8CB6);
            Block(Up*-20,1104,3,788,Glass);
            // Faceted shoreline, continuous river and two bridge crossings.
            const int nx = 46, nz = 32;
            var grid = new Vector3[nx+1,nz+1];
            for (int i = 0; i <= nx; i++)
            for (int j = 0; j <= nz; j++)
            {
                float x = (i-nx/2)*23 + random.Next(-7,8), z = (j-nz/2)*23 + random.Next(-7,8);
                float coast = Mathf.Min(Mathf.Min(517-Mathf.Abs(x),351-Mathf.Abs(z)), (803-Mathf.Abs(x)-Mathf.Abs(z))*.7f);
                float bank = Mathf.Min(coast, Bank(x,z));
                grid[i,j] = new Vector3(x, Mathf.Clamp(bank-10,-24,0), z);
                if (i==0 || j==0) continue;
                var a = grid[i-1,j-1]; var b = grid[i-1,j]; var c = grid[i,j]; var d = grid[i,j-1];
                int tint = bank < 9 ? 0xDDAC73 : Biome(x,z);
                Face(a,b,c,tint,random.Next(96,104)*.01f);
                Face(a,c,d,tint,random.Next(96,104)*.01f);
            }
            for (int i=0; i<75; i++)
            {
                int z = random.Next(-380,380);
                float x = 106 + 65*Mathf.Sin((z+34)*.007f) + random.Next(-24,25);
                Block(new Vector3(x,-16.9f,z),random.Next(5,18),.35f,2,0xADD7ED);
            }
            for (int i=0; i<110; i++)
            {
                float x = random.Next(-541,542), z = random.Next(-388,389);
                if (Mathf.Abs(x)<513 && Mathf.Abs(z)<346) continue;
                Block(new Vector3(x,-16.8f,z),random.Next(6,19),.25f,2,0xADD7ED);
            }
            for (int i=0; i<8; i++)
            {
                Block(new Vector3(-538+(i%2)*1076,-28, (i/2)*250-375),16,2,17,0xD9C08C);
            }
            for (float s = 0; s < track.Length; s += 11)
            {
                float end = Mathf.Min(s+11,track.Length);
                var a = track.At(s); var b = track.At(end);
                var l = Vector3.Cross(track.Direction(s),Up);
                var r = Vector3.Cross(track.Direction(end),Up);
                if (Bank(a.x,a.z)<28)
                {
                    Strip(a,b,l,r,16,-4,5,Beam);
                    for (int i=-1; i<=1; i+=2)
                    {
                        Block(a+l*13*i-Up*19,5,15,5,Wood);
                        Strip(a+l*15*i,b+r*15*i,l,r,1.5f,1,4,Red);
                    }
                }
                else Strip(a,b,l,r,13,.2f,1,0xB1979B);
                Bar(a-l*12+Up*1.3f,a+l*12+Up*1.3f,5,2,Beam);
                for (int i=-1; i<=1; i+=2)
                {
                    var p = a+l*7*i; var q = b+r*7*i;
                    Strip(p,q,l,r,1.5f,3.4f,2,Slate);
                    Strip(p,q,l,r,.875f,5.5f,.6f,0xDEC6C4);
                }
            }

            // Snow line, western mesas, trestle mine and hill country.
            Peak(238,285,73,118); Peak(344,296,88,154); Peak(438,241,61,98);
            Peak(376,0,49,66); Peak(314,-47,44,55);
            Mesa(-432,252,65,84); Mesa(-320,305,58,66); Mesa(-188,308,46,54);
            Mesa(-296,65,50,53); Mesa(-190,38,34,32);
            Block(new Vector3(-432,1,205),48,40,19,Beam);
            Block(new Vector3(-432,2,194),31,33,5,0x1D1C2D);
            Block(new Vector3(-432,38,192),57,7,9,0xDB945C);
            for (int i=-1; i<=1; i+=2) Block(new Vector3(-432+i*21,0,192),6,39,7,0xDB945C);
            for (int j=0; j<5; j++) Ring(new Vector3(-460+j*10,1,172),6,3,random.Next(5,12),Gold,5);
            for (int i=0;i<7;i++)
                Block(new Vector3(-395+i*14,1,-118),11,1,93,i%2==0?Gold:0xDA993A,-9);
            Ring(new Vector3(-283,0,-146),22,14,66,Cream);
            Ring(new Vector3(-283,66,-146),24,0,27,Red);
            House(-448,-164,36); House(-472,-126,28); House(-100,-302,31); House(-41,-307,24);
            var planted = new List<Vector3>();
            for (int n=0; n<520; n++)
            {
                float x = random.Next(-485,485), z = random.Next(-315,315);
                if (Bank(x,z) < 34 || (x<-245 && z<-92) || (x>200 && z>200) || (x<-300 && z>142)) continue;
                int biome = Biome(x,z);
                if (biome!=Moss && n>175) continue;
                Vector3 p = Point(x,z);
                bool clear = true;
                for (float s = 0; s < track.Length; s+=18)
                    if ((track.At(s)-p).sqrMagnitude < 44*44) { clear=false; break; }
                for (int i=0;i<8;i++) if ((Stop(i)-p).sqrMagnitude < 77*77) clear=false;
                foreach (var other in planted) if ((other-p).sqrMagnitude < 27*27) clear=false;
                if (!clear || (x<-135 && z>0 && z<115 && x>-353) ||
                    (x>265 && x<430 && z>-90 && z<50) || (x>-140 && x<0 && z<-275)) continue;
                planted.Add(p);
                if (biome==Sand) Cactus(p);
                else Tree(p,random.Next(9,20),biome==Moss && n%3!=0,biome==0xC7D0F0);
            }
            for (int i=0;i<8;i++)
            {
                Vector3 p=Stop(i);
                Vector3 along=track.Direction(track.Station(i));
                if (along.x < 0) along = -along;
                Vector3 across=Vector3.Cross(along,Up);
                // Extra setback on the two tight inside bends.
                p += across * (i == 5 ? 20 : i == 7 ? 13 : 0);
                int first = vertices.Count;
                Block(Point(0,37)+Up*.6f,95,4,24,0xC9B0B5);
                Block(Point(0,27)+Up*4.8f,92,1,3,Gold);
                House(-12,46,36);
                Block(Point(30,34)+Up*4.8f,3,30,3,Slate);
                Block(Point(30,34)+Up*33,9,10,7,Slate);
                Block(Point(30,30)+Up*35,5,6,2,Gold);
                for (int k=first;k<vertices.Count;k++)
                {
                    Vector3 v=vertices[k];
                    vertices[k]=p+along*v.x+Up*v.y+across*v.z;
                }
            }
        }

        void Peak(float x, float z, float r, float h)
        {
            var p=Point(x,z);
            Ring(p,r,r*.44f,h*.62f,Rock,6,.78f);
            Ring(p+Up*(h*.62f),r*.44f,2,h*.38f,Snow,6,.78f);
        }
        void Mesa(float x, float z, float r, float h)
        {
            var p=Point(x,z);
            Ring(p,r,r*.69f,h*.49f,Rust);
            Ring(p+Up*(h*.49f),r*.69f,r*.67f,h*.13f,0xF7935E);
            Ring(p+Up*(h*.62f),r*.67f,r*.58f,h*.31f,0xC56554);
            Ring(p+Up*(h*.93f),r*.63f,r*.6f,h*.07f,0xE77B4C);
        }
        void House(float x, float z, float w)
        {
            Vector3 p=Point(x,z);
            Block(p,w,25,24,Cream);
            Block(p+Point(0,-12),9,18,3,Beam);
            for (int i=-1;i<=1;i+=2) Block(p+Point(w*.32f*i,-12)+Up*9,6,9,2,Slate);
            Block(p+Up*24,w+7,5,32,0x9F473D);
            Block(p+Up*29,w+4,5,23,Red);
            Block(p+Up*34,w+1,4,12,0xCE6758);
            Block(p+Point(-w*.26f,3)+Up*36,6,11,6,Beam);
        }
        void Tree(Vector3 p, float r, bool leafy, bool snow)
        {
            Ring(p+Point(3,-2)+Up*.15f,r, r,.15f,0x566D3A,7,.7f);
            Block(p,5,r*1.6f,5,Beam);
            if (leafy)
            {
                Ring(p+Up*r,r*.68f,r,r*.79f,Pine);
                Ring(p+Up*(r*1.79f),r,r*.43f,r,0x566D3A);
            }
            else
            {
                Ring(p+Up*(r*.54f),r,0,r*2,Pine);
                Ring(p+Up*(r*1.49f),r*.77f,0,r*1.8f,snow ? Snow : 0x466162);
            }
        }
        void Cactus(Vector3 p)
        {
            Ring(p,5,4,33,Pine,6);
            Block(p+Up*12,23,6,5,Pine);
            for (int i=-1;i<=1;i+=2) Ring(p+Point(i*10,0)+Up*13,3,3,11+4*i,0x566D3A,5);
            Ring(p+Up*33,4,1,4,0xF2617B,5);
        }

        internal void Vehicle(bool loco)
        {
            int paint = loco ? Red : 0x2F5A71;
            Block(Up*8,51,6,23,Slate);
            Block(Up*14,49,12,22,paint);
            Block(Up*19,50,3,23,Gold);
            Block(Up*24+Point(loco ? -12 : 0,0),loco?22:47,10,22,paint);
            Block(Up*34+Point(loco ? -12 : 0,0),loco?27:51,4,26,Slate);
            for (int i=-1; i<=1; i+=2)
            {
                for (int j=-1; j<=1; j++)
                {
                    Block(new Vector3(15*j,6.3f,11*i),10,7,3,0x252C3F);
                    Block(new Vector3(15*j,8,13*i),4,4,2,0xD9C08C);
                    if (!loco || j<0) Block(new Vector3(13*j,25,11*i),9,7,2,Glass);
                }
            }
            if (!loco) return;
            Ring(new Vector3(16,26,0),4,6,10,Slate);
            Ring(new Vector3(16,36,0),7,7,3,0x252C3F);
            Block(new Vector3(25,18,0),4,6,9,0xFFF8DA);
            Block(new Vector3(25,9,0),4,4,26,Red);
        }
        internal void Puff() => Ring(Vector3.zero,1,.62f,.9f,Snow);
        internal void Sails()
        {
            for (int i=0; i<4; i++)
            {
                float a=i*Mathf.PI/2;
                Vector3 v=new(Mathf.Cos(a),Mathf.Sin(a),0), u=new(-v.y,v.x,0);
                Quad(v*5, v*38, v*38+u*9, v*7+u*4, Cream);
                Quad(v*4-u*2,v*39-u*2,v*39,v*4,Wood);
            }
            Block(new Vector3(0,-5,0),10,10,8,Gold);
        }
    }
}
