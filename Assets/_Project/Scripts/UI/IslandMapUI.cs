using System.Collections.Generic;
using LastSignal.World;
using UnityEngine;
using UnityEngine.UI;

namespace LastSignal.UI
{
    /// <summary>
    /// Tactical Island Map overlay [M] plotting Chris's live position & facing arrow across the 1200m
    /// Kora Atoll terrain and managing fog-of-war markers for all 23 DiscoveryZones.
    /// </summary>
    public class IslandMapUI : MonoBehaviour
    {
        [SerializeField] private GameObject rootPanel;
        [SerializeField] private RectTransform mapRect;
        [SerializeField] private RectTransform playerArrow;
        [SerializeField] private Transform markerContainer;
        [SerializeField] private Text coordsText;
        [SerializeField] private Text discoveredCountText;
        [SerializeField] private Text activeMissionText;
        [SerializeField] private Button closeButton;
        [SerializeField] private Transform playerTransform;
        [SerializeField] private DiscoveryZone[] allZones;
        [SerializeField] private Sprite whiteSprite;
        [SerializeField] private float worldSizeMeters = 1200f;

        private sealed class MarkerVisual
        {
            public DiscoveryZone Zone;
            public GameObject FogPatch;
            public GameObject MarkerRoot;
            public Image DotImage;
            public Text LabelText;
        }

        private readonly List<MarkerVisual> _markers = new List<MarkerVisual>();
        private readonly HashSet<string> _storyRevealedIds = new HashSet<string>();
        private Font _uiFont;

        public bool IsOpen => rootPanel != null && rootPanel.activeSelf;

        private void Awake()
        {
            _uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (closeButton != null) closeButton.onClick.AddListener(Close);
            if (rootPanel != null) rootPanel.SetActive(false);
        }

        private void Start()
        {
            BuildMarkers();
            if (allZones != null)
            {
                for (int i = 0; i < allZones.Length; i++)
                {
                    DiscoveryZone dz = allZones[i];
                    if (dz == null) continue;
                    dz.OnZoneDiscovered.AddListener(RefreshMarkers);
                }
            }
            RefreshMarkers();
        }

        private void OnDestroy()
        {
            if (allZones != null)
            {
                for (int i = 0; i < allZones.Length; i++)
                {
                    if (allZones[i] != null) allZones[i].OnZoneDiscovered.RemoveListener(RefreshMarkers);
                }
            }
        }

        private void Update()
        {
            if (!IsOpen) return;

            UpdatePlayerMarker();
            PulseRevealedMarkers();
        }

        public void Open()
        {
            if (rootPanel == null) return;
            rootPanel.SetActive(true);
            RefreshMarkers();
            UpdatePlayerMarker();
            SurvivalHUD.Instance?.SyncPauseStateFromModals();
        }

        public void Close()
        {
            if (rootPanel != null) rootPanel.SetActive(false);
            SurvivalHUD.Instance?.SyncPauseStateFromModals();
        }

        public void RevealLocationIds(params string[] ids)
        {
            if (ids == null) return;
            for (int i = 0; i < ids.Length; i++)
            {
                if (!string.IsNullOrEmpty(ids[i]))
                {
                    _storyRevealedIds.Add(ids[i]);
                }
            }
            RefreshMarkers();
        }

        public void SetMissionHeader(string header, string body)
        {
            if (activeMissionText != null)
            {
                activeMissionText.text = string.IsNullOrEmpty(header) ? body : $"{header}\n{body}";
            }
        }

        public int GetDiscoveredCount()
        {
            if (allZones == null) return 0;
            int count = 0;
            for (int i = 0; i < allZones.Length; i++)
            {
                if (allZones[i] != null && allZones[i].isDiscovered) count++;
            }
            return count;
        }

        private void BuildMarkers()
        {
            if (markerContainer == null || allZones == null) return;

            for (int i = markerContainer.childCount - 1; i >= 0; i--)
            {
                Destroy(markerContainer.GetChild(i).gameObject);
            }
            _markers.Clear();

            for (int i = 0; i < allZones.Length; i++)
            {
                DiscoveryZone dz = allZones[i];
                if (dz == null) continue;

                Vector3 wp = dz.transform.position;
                float u = Mathf.Clamp01(wp.x / worldSizeMeters);
                float v = Mathf.Clamp01(wp.z / worldSizeMeters);

                // Subtle dark fog patch covering undiscovered/unrevealed zones
                GameObject fogGo = new GameObject($"Fog_{dz.locationId}");
                fogGo.transform.SetParent(markerContainer, false);
                RectTransform fRt = fogGo.AddComponent<RectTransform>();
                fRt.anchorMin = new Vector2(u, v);
                fRt.anchorMax = new Vector2(u, v);
                fRt.pivot = new Vector2(0.5f, 0.5f);
                fRt.anchoredPosition = Vector2.zero;
                float fogSize = dz.zoneType == DiscoveryZoneType.Path ? 52f : 72f;
                fRt.sizeDelta = new Vector2(fogSize, fogSize);
                Image fogImg = fogGo.AddComponent<Image>();
                fogImg.sprite = whiteSprite;
                fogImg.color = new Color(0.035f, 0.051f, 0.071f, 0.62f); // #090D12
                fogImg.raycastTarget = false;

                // Visible marker + label when revealed or discovered
                GameObject markGo = new GameObject($"Marker_{dz.locationId}");
                markGo.transform.SetParent(markerContainer, false);
                RectTransform mRt = markGo.AddComponent<RectTransform>();
                mRt.anchorMin = new Vector2(u, v);
                mRt.anchorMax = new Vector2(u, v);
                mRt.pivot = new Vector2(0.5f, 0.5f);
                Vector2 labelShift = dz.locationId == "DZ_Aegis4_Interior" ? new Vector2(0f, -18f) : Vector2.zero;
                mRt.anchoredPosition = labelShift;
                mRt.sizeDelta = new Vector2(14f, 14f);

                Image dotImg = markGo.AddComponent<Image>();
                dotImg.sprite = whiteSprite;
                dotImg.raycastTarget = false;

                GameObject lblGo = new GameObject("Label");
                lblGo.transform.SetParent(markGo.transform, false);
                RectTransform lRt = lblGo.AddComponent<RectTransform>();
                lRt.anchorMin = new Vector2(0.5f, 0.5f);
                lRt.anchorMax = new Vector2(0.5f, 0.5f);
                lRt.pivot = new Vector2(0f, 0.5f);
                lRt.anchoredPosition = new Vector2(10f, 0f);
                lRt.sizeDelta = new Vector2(190f, 22f);

                Text lbl = lblGo.AddComponent<Text>();
                lbl.font = _uiFont;
                lbl.fontSize = dz.zoneType == DiscoveryZoneType.Path ? 10 : 12;
                lbl.fontStyle = dz.zoneType == DiscoveryZoneType.Path ? FontStyle.Normal : FontStyle.Bold;
                lbl.alignment = TextAnchor.MiddleLeft;
                lbl.raycastTarget = false;

                Outline outline = lblGo.AddComponent<Outline>();
                outline.effectColor = new Color(0.02f, 0.03f, 0.04f, 0.95f);
                outline.effectDistance = new Vector2(1f, -1f);

                _markers.Add(new MarkerVisual
                {
                    Zone = dz,
                    FogPatch = fogGo,
                    MarkerRoot = markGo,
                    DotImage = dotImg,
                    LabelText = lbl
                });
            }
        }

        public void RefreshMarkers()
        {
            for (int i = 0; i < _markers.Count; i++)
            {
                MarkerVisual mv = _markers[i];
                if (mv.Zone == null) continue;

                bool discovered = mv.Zone.isDiscovered;
                bool revealed = _storyRevealedIds.Contains(mv.Zone.locationId);
                bool showMarker = discovered || revealed;

                if (mv.FogPatch != null) mv.FogPatch.SetActive(!showMarker);
                if (mv.MarkerRoot != null) mv.MarkerRoot.SetActive(showMarker);
                if (!showMarker) continue;

                if (discovered)
                {
                    Color c = mv.Zone.zoneType == DiscoveryZoneType.Landmark ? new Color(0.95f, 0.78f, 0.25f, 1f) :
                              mv.Zone.zoneType == DiscoveryZoneType.Building ? new Color(0.28f, 0.85f, 0.96f, 1f) :
                              new Color(0.54f, 0.82f, 0.56f, 1f);
                    mv.DotImage.color = c;
                    mv.LabelText.text = mv.Zone.displayName;
                    mv.LabelText.color = c;
                }
                else
                {
                    Color intelCol = new Color(1.0f, 0.62f, 0.14f, 1f);
                    mv.DotImage.color = intelCol;
                    mv.LabelText.text = $"[INTEL] {mv.Zone.displayName}";
                    mv.LabelText.color = intelCol;
                }
            }

            if (discoveredCountText != null && allZones != null)
            {
                discoveredCountText.text = $"LOCATIONS DISCOVERED: {GetDiscoveredCount()} / {allZones.Length}";
            }
        }

        private void UpdatePlayerMarker()
        {
            if (playerTransform == null) return;
            Vector3 p = playerTransform.position;
            if (playerArrow != null)
            {
                float u = Mathf.Clamp01(p.x / worldSizeMeters);
                float v = Mathf.Clamp01(p.z / worldSizeMeters);
                playerArrow.anchorMin = new Vector2(u, v);
                playerArrow.anchorMax = new Vector2(u, v);
                playerArrow.anchoredPosition = Vector2.zero;
                playerArrow.localRotation = Quaternion.Euler(0f, 0f, -playerTransform.eulerAngles.y);
            }
            if (coordsText != null)
            {
                coordsText.text = $"CHRIS POS:  X {p.x:F0}m   Z {p.z:F0}m   ALT {p.y:F1}m";
            }
        }

        private void PulseRevealedMarkers()
        {
            float pulse = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 4.5f);
            for (int i = 0; i < _markers.Count; i++)
            {
                MarkerVisual mv = _markers[i];
                if (mv.Zone == null || mv.Zone.isDiscovered || !_storyRevealedIds.Contains(mv.Zone.locationId)) continue;
                Color c = mv.DotImage.color;
                c.a = pulse;
                mv.DotImage.color = c;
            }
        }
    }
}
