// Miguel Rodríguez Gallego
using UnityEngine;

namespace DevTools.VisualDebug
{
    /// <summary> Builds the draw mesh after every other script's LateUpdate, so shapes drawn there still show </summary>
    [DefaultExecutionOrder(10000)]
    public sealed class DrawLateRender : MonoBehaviour
    {
        public DrawRenderer Owner;

        void LateUpdate()
        {
            if (Owner != null) Owner.Build();
        }
    }
}
