using UnityEngine;
using UnityEngine.InputSystem;

namespace DrivingSim
{
    /// <summary>Speedometer (km/h + gear) and on-screen controls help (F1). IMGUI, no Canvas needed.</summary>
    public class HUD : MonoBehaviour
    {
        public CarController car;

        bool showHelp = true;
        GUIStyle text, big, label;

        void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.f1Key.wasPressedThisFrame) showHelp = !showHelp;
        }

        void OnGUI()
        {
            if (text == null)
            {
                text = new GUIStyle(GUI.skin.label) { fontSize = 15 };
                text.normal.textColor = Color.white;
            }

            // speedometer (bottom right): speed in km/h and current gear
            if (car != null && car.Model != null)
            {
                if (big == null)
                {
                    big = new GUIStyle(GUI.skin.label) { fontSize = 42, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
                    big.normal.textColor = Color.white;
                    label = new GUIStyle(GUI.skin.label) { fontSize = 14, alignment = TextAnchor.MiddleCenter };
                    label.normal.textColor = new Color(1f, 1f, 1f, 0.8f);
                }
                Rect p = new Rect(Screen.width - 236f, Screen.height - 106f, 220f, 90f);
                Color prev = GUI.color;
                GUI.color = new Color(0f, 0f, 0f, 0.55f);
                GUI.DrawTexture(p, Texture2D.whiteTexture);
                GUI.color = prev;
                GUI.Label(new Rect(p.x, p.y + 8f, 140f, 50f), Mathf.RoundToInt(car.SpeedKmh).ToString(), big);
                GUI.Label(new Rect(p.x, p.y + 58f, 140f, 22f), "km/h", label);
                GUI.Label(new Rect(p.x + 140f, p.y + 8f, 80f, 50f), car.gearbox.GearLabel, big);
                GUI.Label(new Rect(p.x + 140f, p.y + 58f, 80f, 22f), "brzina", label);
            }

            if (!showHelp) return;
            Rect r = new Rect(16f, 16f, 340f, 210f);
            Color old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.55f);
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = old;
            GUI.Label(new Rect(r.x + 10f, r.y + 8f, r.width - 20f, r.height - 16f),
                "UPRAVLJANJE\n" +
                "W / Gore - gas,  S / Dolje - kocnica\n" +
                "A D / Lijevo Desno - skretanje\n" +
                "Space - rucna kocnica\n" +
                "R - rikverc (kad auto stoji)\n" +
                "T - automatski / rucni mjenjac\n" +
                "L.Shift / L.Ctrl - brzina gore / dolje\n" +
                "Q / E - zmigavci,  L - svjetla\n" +
                "Backspace - vrati auto na cestu\n" +
                "F1 - sakrij upute\n" +
                "C - first/third person kamera promjena", text);
        }
    }
}
