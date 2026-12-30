using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace IZote
{
    public class SpawnHack : FsmStateAction
    {
        [RequiredField]
        public FsmGameObject gameObject;

        public FsmGameObject spawnPoint;

        public FsmVector3 position;

        public FsmVector3 rotation;

        [UIHint(UIHint.Variable)]
        public FsmGameObject storeObject;

        public void CopyFrom(SpawnObjectFromGlobalPool action)
        {
            if (action == null) return;
            gameObject = action.gameObject;
            spawnPoint = action.spawnPoint;
            position = action.position;
            rotation = action.rotation;
            storeObject = action.storeObject;
        }

        public override void Reset()
        {
            gameObject = null;
            spawnPoint = null;
            position = new FsmVector3 { UseVariable = true };
            rotation = new FsmVector3 { UseVariable = true };
            storeObject = null;
        }

        public override void OnEnter()
        {
            if (gameObject != null && gameObject.Value != null)
            {
                Vector3 zero = Vector3.zero;
                Vector3 up = Vector3.up;
                if (spawnPoint != null && spawnPoint.Value != null)
                {
                    zero = spawnPoint.Value.transform.position;
                    if (position != null && !position.IsNone)
                    {
                        zero += position.Value;
                    }
                    up = (rotation == null || rotation.IsNone)
                        ? spawnPoint.Value.transform.eulerAngles
                        : rotation.Value;
                }
                else
                {
                    if (position != null && !position.IsNone)
                    {
                        zero = position.Value;
                    }
                    if (rotation != null && !rotation.IsNone)
                    {
                        up = rotation.Value;
                    }
                }

                if (gameObject != null)
                {
                    GameObject spawned = UnityEngine.Object.Instantiate(gameObject.Value);
                    spawned.transform.localPosition = zero;
                    spawned.transform.localRotation = Quaternion.Euler(up);
                    IZote.instance?.Log("Instantiated an object.");
                    if (storeObject != null)
                    {
                        storeObject.Value = spawned;
                    }
                }
            }
            Finish();
        }
    }
}
