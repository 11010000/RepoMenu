using System;
using UnityEngine;

namespace RepoMenu
{
    public partial class MenuController
    {
        private void DrawLine(Vector2 pointA, Vector2 pointB, Texture2D tex, float width = 1.5f)
        {
            if (tex == null) return;
            Matrix4x4 matrixBackup = GUI.matrix;

            Vector2 delta = pointB - pointA;
            float angle = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;
            float length = delta.magnitude;

            if (length < 1f) return;

            GUIUtility.RotateAroundPivot(angle, pointA);
            GUI.DrawTexture(new Rect(pointA.x, pointA.y - width * 0.5f, length, width), tex);

            GUI.matrix = matrixBackup;
        }

        private void DrawEspBox(Vector2 screenPos, float boxW, float boxH, Texture2D tex, string label, bool drawTracer)
        {
            float x = screenPos.x - boxW * 0.5f;
            float y = screenPos.y - boxH;
            float t = 1.5f;

            GUI.DrawTexture(new Rect(x, y, boxW, t), tex);
            GUI.DrawTexture(new Rect(x, y + boxH - t, boxW, t), tex);
            GUI.DrawTexture(new Rect(x, y, t, boxH), tex);
            GUI.DrawTexture(new Rect(x + boxW - t, y, t, boxH), tex);

            if (drawTracer)
            {
                Vector2 bottomCenter = new Vector2(Screen.width * 0.5f, Screen.height - 4f);
                DrawLine(bottomCenter, new Vector2(screenPos.x, y + boxH), tex, 1.2f);
            }

            if (!string.IsNullOrEmpty(label))
            {
                GUI.Label(new Rect(screenPos.x - 110f, y - 20f, 220f, 18f), label, _styleEspLabel);
            }
        }
        private readonly System.Collections.Generic.Dictionary<int, Transform> _enemyBodyCache = new System.Collections.Generic.Dictionary<int, Transform>();

        private void ResetEnemyBodyCache()
        {
            _enemyBodyCache.Clear();
        }

        private Transform GetEnemyBodyTransform(Component enemy)
        {
            int id = enemy.GetInstanceID();
            if (_enemyBodyCache.TryGetValue(id, out Transform cached) && cached != null)
                return cached;

            var rb = enemy.GetComponentInChildren(typeof(Rigidbody)) as Rigidbody;
            Transform body = rb != null ? rb.transform : enemy.transform;
            _enemyBodyCache[id] = body;
            return body;
        }

        private void DrawEspOverlay()
        {
            Camera cam = Camera.main;
            if (cam == null) return;

            Vector3 camPos = cam.transform.position;

            // 1. ESP на игроков
            if (_espPlayersOn && GameDirector.instance != null && GameDirector.instance.PlayerList != null)
            {
                foreach (var p in GameDirector.instance.PlayerList)
                {
                    if (p == null || p == PlayerAvatar.instance || !p.gameObject.activeInHierarchy) continue;
                    Vector3 worldPos = p.transform.position;
                    Vector3 sp = cam.WorldToScreenPoint(worldPos + Vector3.up * 0.9f);
                    if (sp.z <= 0.1f) continue;

                    float dist = Vector3.Distance(camPos, worldPos);
                    float h = Mathf.Clamp(1600f / Mathf.Max(dist, 1f), 24f, 180f);
                    float w = h * 0.55f;

                    string pName = (_playerNameField != null ? (_playerNameField.GetValue(p) as string) : null) ?? p.name;
                    DrawEspBox(new Vector2(sp.x, Screen.height - sp.y), w, h, _texEspPlayer, $"{pName} [{dist:F0}м]", _espTracersOn);
                }
            }

            // 2. ESP на врагов
            if (_espEnemiesOn)
            {
                foreach (var enemy in _cachedEnemies)
                {
                    if (enemy == null || !enemy.gameObject.activeInHierarchy) continue;

                    Transform targetTr = GetEnemyBodyTransform(enemy);
                    Vector3 worldPos = targetTr.position;
                    Vector3 sp = cam.WorldToScreenPoint(worldPos + Vector3.up * 1.0f);
                    if (sp.z <= 0.1f) continue;

                    float dist = Vector3.Distance(camPos, worldPos);
                    float h = Mathf.Clamp(1800f / Mathf.Max(dist, 1f), 28f, 200f);
                    float w = h * 0.65f;

                    string eName = enemy.gameObject.name.Replace("(Clone)", "").Replace("Enemy - ", "").Trim();
                    DrawEspBox(new Vector2(sp.x, Screen.height - sp.y), w, h, _texEspEnemy, $"{eName} [{dist:F0}м]", _espTracersOn);
                }
            }


            // 3. ESP на ценные предметы (с фильтром по цене и подсветкой ТОП-3 лута)
            if (_espItemsOn)
            {
                foreach (var item in _cachedItems)
                {
                    if (item == null || !item.gameObject.activeInHierarchy) continue;

                    float dollarVal = GetItemDollarValue(item);
                    bool isTop = _espTopLootOn && _topLootIds.Contains(item.GetInstanceID());

                    if (!isTop && dollarVal < _minItemValueFilter)
                        continue;

                    Vector3 worldPos = item.transform.position;
                    Vector3 sp = cam.WorldToScreenPoint(worldPos + Vector3.up * 0.3f);
                    if (sp.z <= 0.1f) continue;

                    float dist = Vector3.Distance(camPos, worldPos);
                    if (dist > 140f) continue;

                    float size = Mathf.Clamp(750f / Mathf.Max(dist, 1f), 14f, 65f);
                    string iName = item.gameObject.name.Replace("(Clone)", "").Replace("Valuable - ", "").Replace("Valuable ", "").Trim();
                    string prefix = isTop ? "★ TOP ★ " : "";
                    string priceTag = dollarVal > 0f ? $" (${dollarVal:F0})" : "";

                    Texture2D boxTex = isTop ? _texEspTopLoot : _texEspItem;
                    DrawEspBox(new Vector2(sp.x, Screen.height - sp.y), size, size, boxTex, $"{prefix}{iName}{priceTag} [{dist:F0}м]", _espTracersOn && isTop);
                }
            }

            // 4. ESP на точки сдачи лута (Extraction Points)
            if (_espExtractionOn)
            {
                foreach (var ex in _cachedExtractions)
                {
                    if (ex == null || !ex.gameObject.activeInHierarchy) continue;
                    Vector3 worldPos = ex.transform.position;
                    Vector3 sp = cam.WorldToScreenPoint(worldPos + Vector3.up * 1.2f);
                    if (sp.z <= 0.1f) continue;

                    float dist = Vector3.Distance(camPos, worldPos);
                    float size = Mathf.Clamp(1400f / Mathf.Max(dist, 1f), 26f, 110f);

                    DrawEspBox(new Vector2(sp.x, Screen.height - sp.y), size, size, _texEspExtract, $"ТОЧКА СДАЧИ [{dist:F0}м]", _espTracersOn);
                }
            }
        }
    }
}
