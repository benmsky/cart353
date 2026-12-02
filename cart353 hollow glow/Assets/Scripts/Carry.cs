using UnityEngine;

namespace HollowGlow
{
    // shared bits for things you can pick up and drop (lantern, pickaxe)
    public static class Carry
    {
        public const float PickupDistance = 2.2f;

        // floor spot just in front of the player, for dropping stuff
        // ground = the cave piece it landed on, so it goes away with that piece if the cave regenerates
        public static Vector3 DropSpot(Transform player, out Transform ground)
        {
            Vector3 ahead = player.forward;
            ahead.y = 0;
            if (ahead.sqrMagnitude < 0.001f) ahead = Vector3.forward;
            Vector3 start = player.position + ahead.normalized * 0.9f + Vector3.up * 1.5f;
            ground = null;
            // player is on ignore raycast so this won't hit them
            if (!Physics.Raycast(start, Vector3.down, out RaycastHit hit, 5f)) return player.position + ahead.normalized * 0.9f;
            ground = hit.collider.transform;
            return hit.point;
        }

        // facing the same way as the player, flat on the ground
        public static Quaternion DropTurn(Transform player) => Quaternion.Euler(0, player.eulerAngles.y, 0);

        // "Press E to ..." text, row so two prompts don't overlap
        public static void Prompt(string text, int row)
        {
            var style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 22 };
            style.normal.textColor = new Color(1f, 0.92f, 0.78f);
            GUI.Label(new Rect(0, Screen.height * 0.7f + row * 34f, Screen.width, 40), text, style);
        }
    }
}
