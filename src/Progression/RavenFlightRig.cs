using System;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Progression
{
    // Articulate in a common anatomical frame (+X left, +Y up, -Z forward).
    // Convert back through the skin binds: mirrored bones have different local axes.
    internal sealed class RavenFlightRig
    {
        private readonly struct Joint
        {
            internal readonly Transform Bone;
            private readonly Quaternion parentInverse, basis;

            internal Joint(Transform bone, Quaternion parent, Quaternion neutral)
            {
                Bone=bone;
                parentInverse=Quaternion.Inverse(parent);
                basis=neutral;
            }

            internal void Set(Quaternion relative, float weight)
            {
                var target=parentInverse*relative*basis;
                Bone.localRotation=Quaternion.Slerp(Bone.localRotation,target,weight);
            }

            internal Quaternion Bend(float angle) => Quaternion.Inverse(basis)*Pitch(angle)*basis;
        }

        private sealed class Side
        {
            private readonly float sign;
            private readonly Joint clavicle, arm, elbow, wrist, coverts, secondary, primary;
            private readonly Joint thigh, shin, ankle;
            private readonly Transform[] toes;
            internal readonly Transform Pad;

            internal Side(Func<string,Joint> find, string suffix, float sign)
            {
                this.sign=sign;
                clavicle=find("Clavicle"+suffix);
                arm=find("Wing1"+suffix);
                elbow=find("wing2"+suffix);
                wrist=find("wing3"+suffix);
                coverts=find("Wing1feathers1"+suffix);
                secondary=find("wing2feathers2"+suffix);
                primary=find("wing3feathers3"+suffix);
                thigh=find("Leg1"+suffix);
                shin=find("Leg2"+suffix);
                ankle=find("Leg3"+suffix);
                Pad=find("Mid1"+suffix).Bone;
                toes=new[]{Pad,find("Index1"+suffix).Bone,find("Ring1"+suffix).Bone,find("BackTalon1"+suffix).Bone};
            }

            private Quaternion Panel(float elevation,float sweep,float twist)
                => Roll(sign*elevation)*Yaw(-sign*sweep)*Pitch(twist);

            internal Quaternion AnkleRotation => ankle.Bone.rotation;

            internal void Apply(RavenFlightMotion m, Quaternion body, Quaternion planted)
            {
                float w=m.Spread;
                m.Wing(sign,out float upper,out float middle,out float outer,out float sweep,out float twist);
                var root=Panel(upper*.11f,0f,0f);
                var a=Panel(upper,12f+sweep*.55f,twist*.25f);
                var b=Panel(middle,3f-sweep*.22f,twist*.6f);
                var c=Panel(outer,sweep,twist);
                clavicle.Set(root,w);
                arm.Set(Quaternion.Inverse(root)*a,w);
                elbow.Set(Quaternion.Inverse(a)*b,w);
                wrist.Set(Quaternion.Inverse(b)*c,w);
                coverts.Set(Pitch(-twist*.14f),w);
                secondary.Set(Pitch(-twist*.22f+3f*m.Power*m.Beat(.24f)),w);
                primary.Set(Yaw(-sign*(sweep*.18f-9f*m.Brake))*Pitch(5f*m.Power*m.Beat(.32f)),w);

                // Flex the knee under load, extend on release, then trail the feet.
                // The tarsus swings forward independently during the flare.
                float knee=17f*m.Load + 35f*m.Tuck + 9f*m.Reach;
                float heel=-13f*m.Load - 88f*m.Tuck + 22f*m.Reach;
                float foot=-9f*m.Load - 84f*m.Tuck + 14f*m.Reach;
                thigh.Set(Quaternion.Inverse(body)*Pitch(knee),Mathf.Max(w,m.Load));
                shin.Set(Pitch(heel-knee),Mathf.Max(w,m.Load));
                ankle.Set(Pitch(foot-heel),Mathf.Max(w,m.Load));
                var level=Quaternion.Inverse(ankle.Bone.rotation)*planted;
                var plant=Quaternion.Slerp(level,Quaternion.identity,m.Air);
                var curl=ankle.Bend(-28f*m.Tuck);
                var rear=ankle.Bend(50f*m.Tuck);
                for(int i=0;i<toes.Length;i++)
                    toes[i].localRotation=plant*(i==3 ? rear : curl)*toes[i].localRotation;
            }
        }

        private readonly Joint hip, spine, chest, tail, neck, jaw, beak;
        private readonly Side left, right;
        private readonly float beakPitch;
        internal float Length { get; }
        internal float HeadingOffset { get; }

        internal RavenFlightRig(Transform actor,SkinnedMeshRenderer skin,Transform pelvis)
        {
            var bones=skin.bones;
            var binds=skin.sharedMesh.bindposes;
            int root=Array.IndexOf(bones,pelvis);
            if(root<0 || binds.Length!=bones.Length) throw new InvalidOperationException("Missing raven skin binds.");
            var back=pelvis.Find("Spine");
            if(!back) throw new InvalidOperationException("Missing raven spine.");
            var forward=Vector3.ProjectOnPlane(back.position-pelvis.position,Vector3.up).normalized;
            var axis=actor.InverseTransformDirection(forward);
            HeadingOffset=-Mathf.Atan2(axis.x,axis.z)*Mathf.Rad2Deg;
            var toFrame=Quaternion.Inverse(Quaternion.LookRotation(-forward));
            var fromMesh=toFrame*pelvis.rotation*binds[root].rotation;
            Joint Find(string name)
            {
                int i=Array.FindIndex(bones,b=>b && b.name==name);
                int parent=i<0 ? -1 : Array.IndexOf(bones,bones[i].parent);
                if(i<0 || (i!=root && parent<0)) throw new InvalidOperationException("Missing raven joint: "+name);
                var basis=fromMesh*binds[i].inverse.rotation;
                return new Joint(bones[i],i==root ? toFrame*pelvis.parent.rotation : fromMesh*binds[parent].inverse.rotation,basis);
            }
            hip=Find("Hip"); spine=Find("Spine"); chest=Find("Spine1"); tail=Find("Tail");
            neck=Find("Neck"); jaw=Find("Jaw"); beak=Find("Jaw1");
            left=new Side(Find,".l",1f); right=new Side(Find,".r",-1f);
            var bill=fromMesh*(binds[Array.IndexOf(bones,beak.Bone)].inverse.MultiplyPoint3x4(Vector3.zero)
                -binds[Array.IndexOf(bones,jaw.Bone)].inverse.MultiplyPoint3x4(Vector3.zero));
            // The upper bill's actual cutting edge sits 21 degrees above Jaw -> Jaw1.
            beakPitch=Mathf.Atan2(bill.y,-bill.z)*Mathf.Rad2Deg+21f;
            Length=Vector3.Distance(pelvis.position,neck.Bone.position);
        }

        private static Quaternion Pitch(float angle) => Quaternion.AngleAxis(angle,Vector3.right);
        private static Quaternion Yaw(float angle) => Quaternion.AngleAxis(angle,Vector3.up);
        private static Quaternion Roll(float angle) => Quaternion.AngleAxis(angle,Vector3.forward);
        private Vector3 Feet => (left.Pad.position+right.Pad.position)*.5f;

        internal void Apply(RavenFlightMotion m)
        {
            var pads=Feet;
            var leftPlant=left.AnkleRotation;
            var rightPlant=right.AnkleRotation;
            float w=m.Spread;
            var body=Roll(m.Bank)*Pitch(m.Pitch);
            hip.Set(body,w);
            spine.Set(Quaternion.identity,w);
            var extend=Pitch(17f-7f*m.Brake+1.6f*m.Power*m.Beat(.15f));
            chest.Set(extend,w);
            // Stabilize the skull, not just the lower mandible. Look slightly into a turn.
            var reach=Yaw(5f*m.Turn)*Pitch(-48f+16f*m.Brake+.4f*m.Gaze);
            var gaze=Yaw(11f*m.Turn)*Pitch(m.Gaze-beakPitch)*Roll(.2f*m.Bank);
            neck.Set(Quaternion.Inverse(body*extend)*reach,w);
            jaw.Set(Quaternion.Inverse(reach)*gaze,w);
            beak.Set(Pitch(10f),w);
            tail.Set(Yaw(-13f*m.Turn)*Pitch(14f+7f*m.Brake+4f*m.Power*m.Beat(.26f))*Roll(-.32f*m.Bank),w);
            left.Apply(m,body,leftPlant);
            right.Apply(m,body,rightPlant);
            // Keep the pads planted through compression. Only the local skeleton
            // recoils on a downstroke; the actor and camera anchor never bob.
            hip.Bone.position+=(pads-Feet)*(1f-m.Air) - Vector3.up*(m.Air*Length*.042f*m.Power*m.Beat(.075f));
        }
    }
}
