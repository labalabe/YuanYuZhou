using System.Collections;
using UnityEngine;

/// <summary>
/// Damage numbers and hit bursts. No full-screen red flash: damage feedback is a
/// subtle HUD tint handled by ZombieGameManager.
/// </summary>
public class HitFeedback : MonoBehaviour
{
    public Camera MainCamera;

    Material _particleMat;
    Mesh _particleMesh;

    void Start()
    {
        _particleMat = new Material(Shader.Find("Standard"));
        _particleMat.EnableKeyword("_EMISSION");
        // 只借球体的网格：创建后必须立刻隐藏并销毁临时对象，
        // 否则会在复活点 (0,0,0) 留下一个白色默认材质球（Destroy 延迟到帧末，先 SetActive(false) 保险）。
        var tmp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        _particleMesh = tmp.GetComponent<MeshFilter>().sharedMesh;
        tmp.SetActive(false);
        Destroy(tmp);
    }

    public void DamageText(Vector3 position, string text, Color color)
    {
        StartCoroutine(FloatText(position, text, color));
    }

    IEnumerator FloatText(Vector3 position, string text, Color color)
    {
        var go = new GameObject("Damage Number");
        go.transform.position = position;
        var tm = go.AddComponent<TextMesh>();
        GameFont.Apply(tm);
        tm.text = text;
        tm.fontSize = 64;
        tm.characterSize = 0.035f;
        tm.anchor = TextAnchor.MiddleCenter;
        tm.alignment = TextAlignment.Center;
        tm.color = color;

        Vector3 start = position;
        float t = 0f;
        while (t < 0.85f)
        {
            t += Time.deltaTime;
            go.transform.position = start + Vector3.up * (0.55f * t);
            go.transform.LookAt(MainCamera != null ? MainCamera.transform.position : start + Vector3.forward);
            yield return null;
        }
        Destroy(go);
    }

    public void HitBurst(Vector3 position, Color color)
    {
        StartCoroutine(Burst(position, color));
    }

    IEnumerator Burst(Vector3 position, Color color)
    {
        var bits = new GameObject[6];
        var velocities = new Vector3[6];
        for (int i = 0; i < bits.Length; i++)
        {
            bits[i] = new GameObject("Hit Bit");
            bits[i].transform.position = position;
            bits[i].transform.localScale = Vector3.one * 0.035f;
            bits[i].AddComponent<MeshFilter>().sharedMesh = _particleMesh;
            bits[i].AddComponent<MeshRenderer>().sharedMaterial = _particleMat;
            velocities[i] = Random.onUnitSphere * Random.Range(1.2f, 2.8f);
        }
        for (float t = 0f; t < 0.35f; t += Time.deltaTime)
        {
            for (int i = 0; i < bits.Length; i++)
            {
                bits[i].transform.position += velocities[i] * Time.deltaTime;
                velocities[i] += Vector3.down * 4f * Time.deltaTime;
            }
            yield return null;
        }
        for (int i = 0; i < bits.Length; i++) Destroy(bits[i]);
    }
}
