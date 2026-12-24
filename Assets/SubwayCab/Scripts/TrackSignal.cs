using UnityEngine;

namespace SubwayCab
{
    /// <summary>
    /// The departure signal at the end of a platform: red while the train stands there with its doors open, green otherwise.
    /// (In a file of its own: a component that shares another class's file has no script asset, and a scene saved with
    /// one does not load in a built player.)
    /// </summary>
    public class TrackSignal : MonoBehaviour
    {
        public SubwayRoute route;
        public int station;
        public Renderer red, green;
        public Material redOn, redOff, greenOn, greenOff;
        bool _stop;

        void Update()
        {
            bool stop = route != null && route.Cab != null && route.Cab.doorOpen && route.CurrentStation() == station;
            if (stop == _stop) return;
            _stop = stop;
            if (red != null) red.sharedMaterial = stop ? redOn : redOff;
            if (green != null) green.sharedMaterial = stop ? greenOff : greenOn;
        }
    }
}
