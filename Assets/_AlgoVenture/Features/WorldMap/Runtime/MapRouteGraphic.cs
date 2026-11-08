using UnityEngine;
using UnityEngine.UI;

namespace AlgoVenture.Features.WorldMap
{
    /// <summary>Web SVG cubic paths rendered at constant UI stroke width, without raster padding.</summary>
    [ExecuteAlways, RequireComponent(typeof(CanvasRenderer))]
    public sealed class MapRouteGraphic : MaskableGraphic
    {
        public Vector2 referenceSize = new Vector2(200, 98);
        public Vector2 start, control1, control2, end;
        public bool drawJoint;
        public Vector2 joint;
        public bool complete;
        public float outlineWidth = 8;
        public Sprite sourceReference;
        private static readonly Color32 Outline = new Color32(88,64,120,255);
        private static readonly Color32 Core = new Color32(199,175,234,255);
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Stroke(mesh, outlineWidth, Outline);
            Stroke(mesh, outlineWidth * .5f, complete ? new Color32(244,202,72,255) : Core);
            if (drawJoint)
            {
                Disk(mesh, Convert(joint), 5, Outline);
                Disk(mesh, Convert(joint), 3, complete ? new Color32(255,218,64,255) : new Color32(255,245,212,255));
            }
        }
        private Vector2 Convert(Vector2 p)
        {
            Rect r=rectTransform.rect;
            return new Vector2(r.xMin+p.x/referenceSize.x*r.width,r.yMax-p.y/referenceSize.y*r.height);
        }
        private Vector2 At(float t)
        {
            float a=1-t;
            return Convert(a*a*a*start+3*a*a*t*control1+3*a*t*t*control2+t*t*t*end);
        }
        private void Stroke(VertexHelper mesh,float width,Color32 tint)
        {
            const int steps=48;
            Vector2 previous=At(0);
            for(int i=1;i<=steps;i++)
            {
                Vector2 next=At(i/(float)steps);
                Vector2 normal=new Vector2(-(next-previous).y,(next-previous).x).normalized*width*.5f;
                int index=mesh.currentVertCount;
                mesh.AddVert(previous-normal,tint,Vector2.zero);mesh.AddVert(previous+normal,tint,Vector2.zero);
                mesh.AddVert(next+normal,tint,Vector2.zero);mesh.AddVert(next-normal,tint,Vector2.zero);
                mesh.AddTriangle(index,index+1,index+2);mesh.AddTriangle(index,index+2,index+3);
                previous=next;
            }
            Disk(mesh,At(0),width*.5f,tint);Disk(mesh,At(1),width*.5f,tint);
        }
        private static void Disk(VertexHelper mesh,Vector2 center,float radius,Color32 tint)
        {
            const int steps=16;int index=mesh.currentVertCount;
            mesh.AddVert(center,tint,Vector2.zero);
            for(int i=0;i<=steps;i++){float angle=i*Mathf.PI*2/steps;mesh.AddVert(center+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*radius,tint,Vector2.zero);}
            for(int i=0;i<steps;i++)mesh.AddTriangle(index,index+i+1,index+i+2);
        }
    }
}
