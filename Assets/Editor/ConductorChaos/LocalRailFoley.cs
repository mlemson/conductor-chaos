using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace ConductorChaos.Editor
{
    // Only read these specific, locally installed Sonniss GDC 2026 files. No downloads.
    // The edits are local build inputs and deliberately excluded from source control.
    internal static class LocalRailFoley
    {
        const string DefaultBundle = @"D:\Sounds\Sonniss.com-GDC2026-GameAudioBundle";
        const string Output = "Assets/Resources/LocalRailFoley";
        const int Rate = 32000;

        [InitializeOnLoadMethod]
        static void OnLoad()
        {
            if (!Application.isBatchMode) EditorApplication.delayCall += Import;
        }

        [MenuItem("Tools/Conductor Chaos/Audio/Import local train sounds")]
        static void Import()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            var root = Environment.GetEnvironmentVariable("SONNISS_GDC_2026") ?? DefaultBundle;
            if (!Directory.Exists(root)) return;
            try
            {
                if (Bake(root, Output)) AssetDatabase.Refresh();
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException)
            {
                Debug.LogWarning("Optional local train audio skipped: " + ex.Message);
            }
        }

        internal static bool Bake(string root, string output)
        {
            bool changed=false;
            Save("Railbed", "Epic Stock Media - Public Spaces - Basic Transportation Sounds/TRNElec_Electric Train Passby 02 Long Subway Slow_ESM_CPS.wav", 9.4, 12, .8f, true);
            Save("Latch", "InMotionAudio - USA Hotel/DOORMetl_StairWellDoor01_InMotionAudio_USAHotel.wav", 5.025, .68, .84f);
            Save("Slide", "InMotionAudio - USA Hotel/DOORMetl_StairWellDoor01_InMotionAudio_USAHotel.wav", .08, .68, .76f);
            Save("Pop", "InMotionAudio - Instrument Case/OBJLug_Handle_Movement15_InMotionAudio_InstrumentCase.wav", 0, .28, .79f);
            Save("Lock", "Epic Stock Media - HD Lock And Mechanism Sound Design Kit/MECHLtch_Click Deep Mechanism Latch Button Nearfield Thunk 02_ESM_HDLM.wav", 0, .35, .85f);
            Save("Wrench", "Epic Stock Media - HD Game Materials/METLImpt_Metal Old File Impact Tap Against Tire Iron Metallic Hit 01_ESM_HDGM.wav", .082, .36, .72f);
            Save("Points", "Epic Stock Media - HD Lock And Mechanism Sound Design Kit/MACHMech_Mechanism Counting Machine Interact Loose Container Short 01_ESM_HDLM.wav", 0, .25, .79f);
            Save("Coat", "InMotionAudio - Foley T-Shirt/FOLYClth_ClothMovement24_InMotionAudio_FoleyT-Shirt.wav", .08, .42, .56f);
            Save("Ignite", "Ivo Vicic - Campfire - Bonfire FX/24 Campfire, Dropping Fresh Pine Branches in Fire, Crackling, Sizzling Strong, Close 02.wav", 17.42, 1.24, .69f);
            return changed;

            void Save(string key,string file,double start,double seconds,float peak,bool loop=false)
            {
                string input=Path.Combine(root,file);
                string target=Path.Combine(output,key+".wav");
                if (!File.Exists(input) || File.Exists(target)) return;
                float[] pcm;
                try { pcm=ReadCut(input,start,seconds); }
                catch (InvalidDataException ex) { System.Diagnostics.Trace.TraceWarning(ex.Message); return; }
                if (loop)
                {
                    // Only the low part of the cabin recording: keep voices out of the mix.
                    string cabin=Path.Combine(root,"InMotionAudio - The Commute/AMBTran_TrainInterior09_InMotionAudio_UKTrainInteriorAmbience.wav");
                    if (File.Exists(cabin))
                    {
                        float[] rumble=ReadCut(cabin,9.5,seconds);
                        float a=0,b=0,c=0;
                        for(int i=0;i<pcm.Length;i++)
                        {
                            a+=(rumble[i]-a)*.032f;
                            b+=(a-b)*.032f;
                            c+=(b-c)*.032f;
                            pcm[i]+=c*.54f;
                        }
                    }
                    // Equal-power join. The last sample leads directly into the first.
                    int overlap=Rate;
                    int end=pcm.Length-overlap;
                    for(int i=0;i<overlap;i++)
                    {
                        double t=(double)i/overlap*Math.PI*.5;
                        pcm[i]=(float)(pcm[i]*Math.Sin(t)+pcm[end+i]*Math.Cos(t));
                    }
                    Array.Resize(ref pcm,end);
                }
                else
                {
                    for(int i=0;i<pcm.Length;i++)
                        pcm[i]*=Math.Min(1f,Math.Min(i/48f,(pcm.Length-i-1)/1200f));
                }
                float max=.01f;
                foreach(float sample in pcm) max=Math.Max(max,Math.Abs(sample));
                Directory.CreateDirectory(output);
                using var stream=new FileStream(target,FileMode.CreateNew,FileAccess.Write);
                using var writer=new BinaryWriter(stream);
                writer.Write(Encoding.ASCII.GetBytes("RIFF"));
                writer.Write(36+pcm.Length*2);
                writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                writer.Write(16); writer.Write((short)1); writer.Write((short)1);
                writer.Write(Rate); writer.Write(Rate*2); writer.Write((short)2); writer.Write((short)16);
                writer.Write(Encoding.ASCII.GetBytes("data"));
                writer.Write(pcm.Length*2);
                foreach(float sample in pcm) writer.Write((short)(32767*peak*sample/max));
                changed=true;
            }
        }

        // The source cuts are 24-bit stereo PCM, at 96 or 192 kHz.
        static float[] ReadCut(string path,double start,double seconds)
        {
            using var reader=new BinaryReader(File.OpenRead(path));
            var stream=reader.BaseStream;
            stream.Position=12;
            int rate=0;
            while (stream.Position+8<=stream.Length)
            {
                var chunk=Encoding.ASCII.GetString(reader.ReadBytes(4));
                uint length=reader.ReadUInt32();
                long next=stream.Position+length+(length&1);
                if (chunk=="fmt ")
                {
                    ushort tag=reader.ReadUInt16();
                    if ((tag!=1 && tag!=65534) || reader.ReadInt16()!=2) break;
                    rate=reader.ReadInt32();
                    reader.ReadInt32();
                    if (reader.ReadInt16()!=6 || reader.ReadInt16()!=24) break;
                    if (tag==65534)
                    {
                        stream.Position+=8;
                        if (length<40 || reader.ReadUInt32()!=1) break;
                    }
                }
                if (chunk=="data" && (rate==96000 || rate==192000))
                {
                    int step=rate/Rate, count=(int)(seconds*Rate);
                    int offset=(int)(start*rate)*6;
                    int bytes=count*step*6;
                    if (offset+bytes>length) break;
                    stream.Position+=offset;
                    byte[] data=reader.ReadBytes(bytes);
                    if (data.Length!=bytes) break;
                    var pcm=new float[count];
                    float slow=0, low=0, filtered=0;
                    for(int i=0,k=0;i<count;i++)
                    {
                        float sum=0;
                        for(int j=0;j<step;j++,k+=6)
                        {
                            float v=(Read24(k)+Read24(k+3))/16777216f;
                            slow+=(v-slow)*(.006f/step);
                            low+=(v-slow-low)*(1.43f/step);
                            filtered+=(low-filtered)*(1.43f/step);
                            sum+=filtered;
                        }
                        pcm[i]=sum/step;
                    }
                    return pcm;
                    int Read24(int pos) => (data[pos] | data[pos+1]<<8 | data[pos+2]<<16)<<8>>8;
                }
                stream.Position=next;
            }
            throw new InvalidDataException("Unexpected WAV format: " + Path.GetFileName(path));
        }
    }
}
