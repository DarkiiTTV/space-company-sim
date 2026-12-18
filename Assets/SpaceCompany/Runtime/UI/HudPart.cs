using UnityEngine.UIElements;

namespace SpaceCompany.Runtime.UI
{
    /// <summary>One piece of the interface. Built once, then refreshed every frame from game state.</summary>
    public abstract class HudPart
    {
        protected HudPart(PrototypeHud hud, VisualElement root)
        {
            Hud = hud;
            Root = root;
        }

        protected PrototypeHud Hud { get; }
        protected SpaceCompanyGame Game => Hud.Game;

        /// <summary>The element this part lives in.</summary>
        public VisualElement Root { get; }

        public virtual bool Visible
        {
            get => Ui.IsShown(Root);
            set => Ui.Show(Root, value);
        }

        public abstract void Refresh();
    }
}
