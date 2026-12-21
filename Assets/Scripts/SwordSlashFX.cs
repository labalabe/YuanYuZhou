using UnityEngine;

/// <summary>
/// 挥砍瞬间的弧形剑风：两层扇形刀光（外层弥散 + 内层亮刃），正对玩家视野，
/// 0.20 秒内扩张并淡出。只在挥砍时短暂生成，不常驻。
/// </summary>
public static class SwordSlashFX
{
    const float Life = 0.20f;
    const float SpreadDeg = 150f;

    /// <summary>origin 为挥砍起点，forward 为挥砍方向，reach 为刀光半径。</summary>
    public static void Slash(Vector3 origin, Vector3 forward, float reach, Color color)
    {
        var go = new GameObject("SwordSlashFX");
        Vector3 dir = forward.sqrMagnitude < 0.001f ? Vector3.forward : forward.normalized;
        go.transform.position = origin + dir * 0.55f + Vector3.up * 0.10f;
        // 正对玩家视野：双层弧面始终能被看到
        if (Camera.main != null)
            go.transform.rotation = Quaternion.LookRotation(Camera.main.transform.forward);
        else
            go.transform.rotation = Quaternion.LookRotation(dir);

        var outer = new GameObject("Outer");
        outer.transform.SetParent(go.transform, false);
        var mf = outer.AddComponent<MeshFilter>();
        mf.sharedMesh = Fan(reach, reach * 0.34f, 16);
        var outerMat = Mat(Color.Lerp(color, Color.white, 0.15f), 0.38f);
        outer.AddComponent<MeshRenderer>().sharedMaterial = outerMat;

        var edge = new GameObject("Edge");
        edge.transform.SetParent(go.transform, false);
        var mf2 = edge.AddComponent<MeshFilter>();
        mf2.sharedMesh = Fan(reach, reach * 0.78f, 16);
        var edgeMat = Mat(Color.Lerp(color, Color.white, 0.65f), 0.82f);
        edge.AddComponent<MeshRenderer>().sharedMaterial = edgeMat;

        var fader = go.AddComponent<Fader>();
        fader.Init(Life, outerMat, edgeMat, mf.sharedMesh, mf2.sharedMesh);
    }

    /// <summary>扇形网格：局部 XY 平面，圆心在原点，从 -Spread/2 到 +Spread/2 展开。</summary>
    static Mesh Fan(float outerR, float innerR, int segments)
    {
        var mesh = new Mesh();
        var v = new Vector3[(segments + 1) * 2];
        var tri = new int[segments * 6];
        for (int i = 0; i <= segments; i++)
        {
            float a = (-SpreadDeg * 0.5f + SpreadDeg * i / segments) * Mathf.Deg2Rad;
            // 从正上方开始向两侧展开，像一道横扫的刀弧
            Vector3 d = new Vector3(Mathf.Sin(a), Mathf.Cos(a), 0f);
            v[i * 2] = d * innerR;
            v[i * 2 + 1] = d * outerR;
        }
        for (int i = 0; i < segments; i++)
        {
            int o = i * 6;
            int k = i * 2;
            tri[o] = k; tri[o + 1] = k + 1; tri[o + 2] = k + 2;
            tri[o + 3] = k + 1; tri[o + 4] = k + 3; tri[o + 5] = k + 2;
        }
        mesh.vertices = v;
        mesh.triangles = tri;
        mesh.RecalculateBounds();
        return mesh;
    }

    static Material Mat(Color color, float alpha)
    {
        var m = new Material(Shader.Find("Sprites/Default"));
        m.color = new Color(color.r, color.g, color.b, alpha);
        return m;
    }

    class Fader : MonoBehaviour
    {
        float _age;
        float _life;
        Material _outer;
        Material _edge;
        Mesh _outerMesh;
        Mesh _edgeMesh;
        float _outerA;
        float _edgeA;

        public void Init(float life, Material outer, Material edge, Mesh outerMesh, Mesh edgeMesh)
        {
            _life = life;
            _outer = outer;
            _edge = edge;
            _outerMesh = outerMesh;
            _edgeMesh = edgeMesh;
            _outerA = outer.color.a;
            _edgeA = edge.color.a;
        }

        void OnDestroy()
        {
            if (_outerMesh != null) Destroy(_outerMesh);
            if (_edgeMesh != null) Destroy(_edgeMesh);
        }

        void Update()
        {
            _age += Time.deltaTime;
            float t = Mathf.Clamp01(_age / _life);
            float fade = (1f - t) * (1f - t);
            transform.localScale = Vector3.one * Mathf.Lerp(0.78f, 1.22f, t);
            if (_outer != null) _outer.color = new Color(_outer.color.r, _outer.color.g, _outer.color.b, _outerA * fade);
            if (_edge != null) _edge.color = new Color(_edge.color.r, _edge.color.g, _edge.color.b, _edgeA * fade);
            if (t >= 1f)
            {
                if (_outer != null) Destroy(_outer);
                if (_edge != null) Destroy(_edge);
                Destroy(gameObject);
            }
        }
    }
}
