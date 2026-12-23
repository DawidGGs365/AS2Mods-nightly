using System;
using UnityEngine;
using UnityEngine.UI;

namespace UnofficialUpdate.TabletExt
{
    /// <summary>
    /// Sits on the tablet's app bar ("Tablet screen/Menu") once it is wrapped in the scroll viewport. The viewport carries
    /// the bar's background image, but the game hides the bar by switching off "Menu" itself (photo mode lists it in
    /// PhotoModeTabletUI._tabletBackgrounds), which would leave the viewport's background behind as a bar on the left.
    /// So the background follows the bar's own on/off state.
    /// </summary>
    public class AppBarSync : MonoBehaviour
    {
        public AppBarSync(IntPtr ptr) : base(ptr) { }

        public Image? Background;

        private void OnEnable() { if (Background != null) Background.enabled = true; }

        private void OnDisable() { if (Background != null) Background.enabled = false; }
    }
}
