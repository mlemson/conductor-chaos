using System;

namespace ConductorChaos
{
    // One-shot Foley at 32 kHz. All pitches in Hz, all envelopes in seconds.
    internal static class CartoonFoley
    {
        internal enum Cue { Toot, Arrive, Rails, Pop, Locked, Brake, Slide, Latch, Bump, Wrong, Warning, Won, Failed }
        internal const int Rate = 32000;
        internal static float[] Render(Cue cue)
        {
            var random = new Random(282 + (int)cue);
            float[] mix = new float[Rate * 2];
            int length = 0;
            // Phase accumulation avoids clicks when a reed bends or a spring oscillates.
            void Tone(double at, double seconds, double from, double to, double gain, double attack = .003,
                double decay = 3, double wobble = 0, double harmonics = .08)
            {
                double phase = 0;
                int offset = (int)(at*Rate), n = (int)(seconds*Rate);
                for (int i=0; i<n; i++)
                {
                    double t = (double)i/Rate, u = (double)i/n;
                    double f = to + (from-to)*Math.Exp(-6*u) + wobble*Math.Sin(t*43)*Math.Exp(-2*u);
                    phase += 2*Math.PI*f/Rate;
                    double envelope = Math.Min(1,t/attack)*Math.Min(1,(seconds-t)/.021)*Math.Exp(-decay*u);
                    mix[offset+i] += (float)(gain*envelope*(Math.Sin(phase)+harmonics*(Math.Sin(2*phase)+.42*Math.Sin(3*phase))));
                }
                length = Math.Max(length, offset+n);
            }
            void Air(double at, double seconds, double gain, double low, double high, double decay=4)
            {
                double a=0, b=0;
                int offset=(int)(at*Rate), n=(int)(seconds*Rate);
                for (int i=0; i<n; i++)
                {
                    double x=random.NextDouble()*2-1;
                    a += (x-a)*high;
                    b += (x-b)*low;
                    double env = Math.Min(1,i/55.0)*Math.Min(1,(n-i)/450.0)*Math.Exp(-decay*i/n);
                    mix[offset+i] += (float)((a-b)*gain*env);
                }
                length = Math.Max(length, offset+n);
            }
            void Chime(double at, double note)
            {
                Tone(at,.61,note*1.013,note,.52,.002,4);
                Tone(at,.36,note*2.013,note*2.013,.16,.001,5);
                Tone(at,.18,note*3.47,note*3.47,.085,.001,6);
                Air(at,.039,.14,.12,.89);
            }
            void Whistle(double at, double note, double duration)
            {
                Air(at,duration+.08,.45,.05,.32,2);
                Tone(at,duration,note*.69,note,.42,.032,.8,11,.17);
                Tone(at+.018,duration,note*1.1,note*1.25,.25,.043,1,7,.13);
                Tone(at+.021,duration,note*1.31,note*1.51,.19,.055,1.3,6,.1);
            }
            void Knock(double at, double scale)
            {
                Tone(at,.158,202,79,.62*scale,.0015,6);
                Tone(at,.093,478,375,.29*scale,.001,5);
                Tone(at,.138,1240,1210,.09*scale,.001,6);
                Air(at,.096,scale*.75,.032,.62,6);
                Air(at,.21,scale*.73,.003,.085,4);
            }
            switch (cue)
            {
                case Cue.Toot: Whistle(0,472,.14); Whistle(.189,565,.29); break;
                case Cue.Arrive: Chime(0,784); Chime(.124,1175); break;
                case Cue.Rails: Knock(0,.92); Knock(.103,.69); Air(0,.27,.39,.002,.048,2); break;
                case Cue.Pop: Tone(0,.124,225,918,.61,.006,3,28,.12); Air(0,.066,.36,.15,.78); break;
                case Cue.Locked: Knock(0,.72); Tone(.055,.175,340,132,.48,.006,3,23,.32); break;
                case Cue.Brake:
                    Air(0,.68,.78,.012,.27,2);
                    Tone(.035,.48,1398,621,.11,.08,1.8,94,.22);
                    Tone(.06,.41,981,490,.15,.06,2,70);
                    Knock(.41,.44); break;
                case Cue.Slide:
                    Knock(0,.56); Air(.025,.39,.68,.018,.39,2);
                    Tone(.03,.318,289,607,.28,.04,2,87,.3); break;
                case Cue.Latch: Knock(0,1); Knock(.048,.48); Tone(.02,.23,752,682,.18,.001,5); break;
                case Cue.Bump:
                    Knock(0,.88); Tone(.01,.53,421,101,.64,.005,3,87,.28);
                    Tone(.024,.44,844,204,.16,.004,3,155); break;
                case Cue.Wrong:
                    Tone(0,.16,347,304,.37,.012,1,4,.48);
                    Tone(.168,.39,298,143,.51,.018,1.6,19,.49); break;
                case Cue.Warning: Chime(0,988); Chime(.16,988); break;
                case Cue.Won: Chime(0,523); Chime(.115,659); Chime(.23,784); Whistle(.37,1046,.48); break;
                case Cue.Failed:
                    Tone(0,.32,328,281,.46,.03,1.2,9,.48);
                    Tone(.31,.77,271,89,.54,.025,1.45,28,.6); Knock(.99,.52); break;
            }
            Array.Resize(ref mix,length);
            for (int i=0; i<length; i++) mix[i]=(float)(.92*Math.Tanh(mix[i]*1.3));
            return mix;
        }
    }
}
