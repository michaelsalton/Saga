using UnityEngine;

namespace Saga.UI
{
    [CreateAssetMenu(menuName = "Saga/Loading Tips")]
    public class LoadingTips : ScriptableObject
    {
        [TextArea] public string[] tips;
    }
}
