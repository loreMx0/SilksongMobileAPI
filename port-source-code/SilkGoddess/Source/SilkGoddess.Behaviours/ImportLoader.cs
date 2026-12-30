using System;
using System.Linq;
using UnityEngine;

namespace SilkGoddess.Behaviours;

internal class ImportLoader : MonoBehaviour
{
	internal static GameObject? threadstorm;

	internal static GameObject? burst;

	internal static GameObject? circlef;

	internal static GameObject? wraith;

	internal static GameObject? wraithanim;

	internal static RuntimeAnimatorController? stormanim;

	internal static RuntimeAnimatorController? burstanim;

	internal static tk2dSpriteCollectionData? wraithsprite;

	internal static AudioClip? stormsound;

	private static bool _templatesInitialized;

	internal static RuntimeAnimatorController? stormanims => stormanim;

	internal static void SetupTemplates()
	{
		try
		{
			Transform containerTransform = AndroidAssetHelper.GetContainerTransform();
			GameObject val = AssetManager.Get<GameObject>("Song Reed Grand SK");
			if ((UnityEngine.Object)val != (UnityEngine.Object)null)
			{
				if ((UnityEngine.Object)threadstorm == (UnityEngine.Object)null)
				{
					Transform val2 = val.transform.Find("grand_reed_spell_sphere") ?? val.GetComponentsInChildren<Transform>(true).FirstOrDefault((Transform t) => ((UnityEngine.Object)t).name == "grand_reed_spell_sphere");
					if ((UnityEngine.Object)val2 != (UnityEngine.Object)null)
					{
						threadstorm = ((Component)val2).gameObject;
						threadstorm.transform.SetParent(containerTransform, false);
						threadstorm.transform.localPosition = Vector3.zero;
					}
				}
				if ((UnityEngine.Object)burst == (UnityEngine.Object)null)
				{
					Transform val3 = val.transform.Find("Focus Blast") ?? val.GetComponentsInChildren<Transform>(true).FirstOrDefault((Transform t) => ((UnityEngine.Object)t).name == "Focus Blast");
					if ((UnityEngine.Object)val3 != (UnityEngine.Object)null)
					{
						burst = ((Component)val3).gameObject;
						burst.transform.SetParent(containerTransform, false);
						burst.transform.localPosition = Vector3.zero;
					}
				}
			}
			if ((UnityEngine.Object)circlef == (UnityEngine.Object)null)
			{
				circlef = AssetManager.Get<GameObject>("Cross Slash");
			}
			if ((UnityEngine.Object)wraith == (UnityEngine.Object)null)
			{
				wraith = AssetManager.Get<GameObject>("Wraith");
			}
			if ((UnityEngine.Object)wraithanim == (UnityEngine.Object)null)
			{
				wraithanim = AssetManager.Get<GameObject>("Wraith Anim");
			}
			GameObject val4 = AssetManager.Get<GameObject>("Wraith Cln");
			wraithsprite = (tk2dSpriteCollectionData?)(((UnityEngine.Object)val4 != (UnityEngine.Object)null) ? ((object)val4.GetComponent<tk2dSpriteCollectionData>()) : ((object)AndroidAssetHelper.GetCachedWraithCollection()));
			stormanim = AssetManager.Get<RuntimeAnimatorController>("spell_sphere") ?? AndroidAssetHelper.GetCachedAnimator("spell_sphere");
			burstanim = AssetManager.Get<RuntimeAnimatorController>("focus_blast_grand_reed") ?? AndroidAssetHelper.GetCachedAnimator("focus_blast_grand_reed");
			stormsound = AndroidAssetHelper.GetCachedStormSound();
			if ((UnityEngine.Object)threadstorm != (UnityEngine.Object)null)
			{
				Animator component = threadstorm.GetComponent<Animator>();
				if ((UnityEngine.Object)component != (UnityEngine.Object)null)
				{
					if ((UnityEngine.Object)stormanim != (UnityEngine.Object)null)
					{
						component.runtimeAnimatorController = stormanim;
					}
					component.cullingMode = (AnimatorCullingMode)0;
				}
				Transform val5 = threadstorm.transform.Find("damager");
				if ((UnityEngine.Object)val5 != (UnityEngine.Object)null)
				{
					((Component)val5).gameObject.SetActive(true);
					CircleCollider2D component2 = ((Component)val5).GetComponent<CircleCollider2D>();
					if ((UnityEngine.Object)component2 != (UnityEngine.Object)null)
					{
						((Behaviour)component2).enabled = true;
					}
				}
				Transform val6 = threadstorm.transform.Find("sphere_ground_blast");
				if ((UnityEngine.Object)val6 != (UnityEngine.Object)null)
				{
					val6.SetParent((Transform)null);
					UnityEngine.Object.DestroyImmediate((UnityEngine.Object)(object)((Component)val6).gameObject);
				}
				Transform val7 = threadstorm.transform.Find("Particle_rocks_small");
				if ((UnityEngine.Object)val7 != (UnityEngine.Object)null)
				{
					val7.SetParent((Transform)null);
					UnityEngine.Object.DestroyImmediate((UnityEngine.Object)(object)((Component)val7).gameObject);
				}
				CameraControlAnimationEvents component3 = threadstorm.GetComponent<CameraControlAnimationEvents>();
				if ((UnityEngine.Object)component3 != (UnityEngine.Object)null)
				{
					UnityEngine.Object.DestroyImmediate((UnityEngine.Object)component3);
				}
				DeactivateAfterDelay component4 = threadstorm.GetComponent<DeactivateAfterDelay>();
				if ((UnityEngine.Object)component4 != (UnityEngine.Object)null)
				{
					UnityEngine.Object.DestroyImmediate((UnityEngine.Object)component4);
				}
				threadstorm.transform.localScale = new Vector3(0.5f, 0.5f, 0.5f);
				threadstorm.SetActive(false);
			}
			if ((UnityEngine.Object)burst != (UnityEngine.Object)null)
			{
				Animator component5 = burst.GetComponent<Animator>();
				if ((UnityEngine.Object)component5 != (UnityEngine.Object)null)
				{
					if ((UnityEngine.Object)burstanim != (UnityEngine.Object)null)
					{
						component5.runtimeAnimatorController = burstanim;
					}
					component5.cullingMode = (AnimatorCullingMode)0;
				}
				Transform val8 = burst.transform.Find("damager");
				if ((UnityEngine.Object)val8 != (UnityEngine.Object)null)
				{
					val8.SetParent((Transform)null);
					UnityEngine.Object.DestroyImmediate((UnityEngine.Object)(object)((Component)val8).gameObject);
				}
				burst.SetActive(false);
			}
			if ((UnityEngine.Object)circlef != (UnityEngine.Object)null)
			{
				Transform val9 = circlef.transform.Find("lace");
				if ((UnityEngine.Object)val9 != (UnityEngine.Object)null)
				{
					val9.SetParent((Transform)null);
					UnityEngine.Object.DestroyImmediate((UnityEngine.Object)(object)((Component)val9).gameObject);
				}
				Transform val10 = circlef.transform.Find("hero damager");
				if ((UnityEngine.Object)val10 != (UnityEngine.Object)null)
				{
					val10.SetParent((Transform)null);
					UnityEngine.Object.DestroyImmediate((UnityEngine.Object)(object)((Component)val10).gameObject);
				}
				DamageHero[] componentsInChildren = circlef.GetComponentsInChildren<DamageHero>(true);
				foreach (DamageHero val11 in componentsInChildren)
				{
					if ((UnityEngine.Object)val11 != (UnityEngine.Object)null && (UnityEngine.Object)((Component)val11).gameObject != (UnityEngine.Object)circlef)
					{
						((Component)val11).transform.SetParent((Transform)null);
						UnityEngine.Object.DestroyImmediate((UnityEngine.Object)((Component)val11).gameObject);
					}
				}
				Animator[] componentsInChildren2 = circlef.GetComponentsInChildren<Animator>(true);
				foreach (Animator val12 in componentsInChildren2)
				{
					if ((UnityEngine.Object)val12 != (UnityEngine.Object)null)
					{
						val12.cullingMode = (AnimatorCullingMode)0;
					}
				}
			}
			if ((UnityEngine.Object)wraith != (UnityEngine.Object)null)
			{
				tk2dSpriteAnimation val13 = (tk2dSpriteAnimation)(((UnityEngine.Object)wraithanim != (UnityEngine.Object)null) ? ((object)wraithanim.GetComponent<tk2dSpriteAnimation>()) : ((object)AndroidAssetHelper.GetCachedWraithAnim()));
				if ((UnityEngine.Object)val13 != (UnityEngine.Object)null)
				{
					tk2dSpriteAnimator component6 = wraith.GetComponent<tk2dSpriteAnimator>();
					if ((UnityEngine.Object)component6 != (UnityEngine.Object)null)
					{
						component6.Library = val13;
					}
				}
				if ((UnityEngine.Object)wraithsprite != (UnityEngine.Object)null)
				{
					tk2dSprite component7 = wraith.GetComponent<tk2dSprite>();
					if ((UnityEngine.Object)component7 != (UnityEngine.Object)null)
					{
						((tk2dBaseSprite)component7).collection = wraithsprite;
					}
				}
				Rigidbody2D component8 = wraith.GetComponent<Rigidbody2D>();
				if ((UnityEngine.Object)component8 != (UnityEngine.Object)null)
				{
					component8.collisionDetectionMode = (CollisionDetectionMode2D)1;
				}
				wraith.SetActive(false);
			}
			_templatesInitialized = true;
			InternalLogger.Log(string.Format("[absg] ImportLoader.SetupTemplates complete: threadstorm={0}, stormanim={1}, circlef={2}, wraith={3}, stormsound={4}", (UnityEngine.Object)threadstorm != (UnityEngine.Object)null, ((UnityEngine.Object)stormanim != (UnityEngine.Object)null) ? ((UnityEngine.Object)stormanim).name : "NULL", (UnityEngine.Object)circlef != (UnityEngine.Object)null, (UnityEngine.Object)wraith != (UnityEngine.Object)null, (UnityEngine.Object)stormsound != (UnityEngine.Object)null));
		}
		catch (Exception arg)
		{
			InternalLogger.LogError($"[absg] ImportLoader.SetupTemplates failed: {arg}");
		}
	}

	internal static GameObject? GetThreadStorm()
	{
		if (!_templatesInitialized && AssetManager.IsReady)
		{
			SetupTemplates();
		}
		if ((UnityEngine.Object)threadstorm != (UnityEngine.Object)null && (UnityEngine.Object)stormanim != (UnityEngine.Object)null)
		{
			Animator component = threadstorm.GetComponent<Animator>();
			if ((UnityEngine.Object)component != (UnityEngine.Object)null && (UnityEngine.Object)component.runtimeAnimatorController == (UnityEngine.Object)null)
			{
				component.runtimeAnimatorController = stormanim;
			}
		}
		return threadstorm;
	}

	internal static GameObject? GetWraith()
	{
		if (!_templatesInitialized && AssetManager.IsReady)
		{
			SetupTemplates();
		}
		return wraith;
	}

	internal static GameObject? GetCircle()
	{
		if (!_templatesInitialized && AssetManager.IsReady)
		{
			SetupTemplates();
		}
		return circlef;
	}

	internal static GameObject? GetBurst()
	{
		if (!_templatesInitialized && AssetManager.IsReady)
		{
			SetupTemplates();
		}
		return burst;
	}

	internal static AudioClip? GetAudioStorm()
	{
		if ((UnityEngine.Object)stormsound == (UnityEngine.Object)null)
		{
			stormsound = AndroidAssetHelper.GetCachedStormSound();
		}
		return stormsound;
	}

	private void OnDestroy()
	{
		AssetManager.UnloadManualBundles();
	}
}
