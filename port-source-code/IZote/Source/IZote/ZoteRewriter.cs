using System;
using System.Collections.Generic;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using Satchel;
using UnityEngine;

namespace IZote
{
    internal class ZoteRewriter
    {
        private GameObject greyPrinceTemplate;
        internal bool ready;
        internal GameObject slamEffectNew;
        private List<GameObject> waveQueue = new List<GameObject>();
        private List<GameObject> summonQueue = new List<GameObject>();
        private Dictionary<string, GameObject> prefabs = new Dictionary<string, GameObject>();
        private GameObject currentEnemy;

        public void Initialize(Dictionary<string, Dictionary<string, GameObject>> preloadedObjects)
        {
            greyPrinceTemplate = preloadedObjects["GG_Grey_Prince_Zote"]["Grey Prince"];
            GameObject battleControl = preloadedObjects["GG_Mighty_Zote"]["Battle Control"];

            List<(string, string, string)> list = new List<(string, string, string)>
            {
                ("Zotelings", "Ordeal Zoteling", "Ordeal Zoteling")
            };

            foreach (var (item, item2, key) in list)
            {
                GameObject gameObject;
                if (item2 != "")
                {
                    gameObject = battleControl.transform.Find(item).gameObject.transform.Find(item2).gameObject;
                }
                else
                {
                    gameObject = battleControl.transform.Find(item).gameObject;
                }

                UnityEngine.Object.Destroy(gameObject.GetComponent<PersistentBoolItem>());
                UnityEngine.Object.Destroy(gameObject.GetComponent<ConstrainPosition>());
                prefabs[key] = gameObject;
                IZote.instance.Log("Minion added: " + gameObject.name + ".");
            }
        }

        private static void ReplaceSpawnActionWithHack(PlayMakerFSM control, string stateName, int index)
        {
            FsmState state = control.GetState(stateName);
            if (state == null || state.Actions == null || index < 0 || index >= state.Actions.Length)
                return;

            SpawnHack spawnHack = new SpawnHack();
            spawnHack.CopyFrom(state.Actions[index] as SpawnObjectFromGlobalPool);
            try { spawnHack.Init(state); } catch { }
            state.Actions[index] = spawnHack;
        }

        private void RewriteInitStates(PlayMakerFSM control)
        {
            control.RemoveTransition("Init", "FINISHED");
            control.AddTransition("Init", "FINISHED", "Level 3");

            control.RemoveAction("Dormant", 3);
            control.AddCustomAction("Dormant", () =>
            {
                control.SetState("Enter 1");
            });

            control.RemoveAction("Enter 1", 5);
            control.RemoveAction("Enter 1", 3);
            control.AddCustomAction("Enter 1", () =>
            {
                control.SetState("Activate");
            });

            control.RemoveAction("Activate", 3);
            control.RemoveAction("Activate", 2);
            control.RemoveAction("Activate", 1);
            control.AddCustomAction("Activate", () =>
            {
                control.transform.localPosition = new Vector3(0.1f, 1.1f, 0.001f);
            });
            control.RemoveTransition("Activate", "FINISHED");
            control.AddTransition("Activate", "FINISHED", "Roar");

            Wait wait = new Wait
            {
                time = 3f,
                realTime = false
            };
            FsmEvent[] fsmEvents = control.FsmEvents;
            if (fsmEvents != null)
            {
                foreach (FsmEvent fsmEvent in fsmEvents)
                {
                    if (fsmEvent != null && fsmEvent.Name == "FINISHED")
                    {
                        wait.finishEvent = fsmEvent;
                    }
                }
            }
            if (wait.finishEvent == null)
            {
                wait.finishEvent = FsmEvent.Finished;
            }

            control.RemoveAction("Roar", 7);
            control.RemoveAction("Roar", 4);
            control.RemoveAction("Roar", 0);
            control.AddAction("Roar", wait);
            control.AddTransition("Roar", "FINISHED", "Set Damage");

            control.AddCustomAction("Set Damage", () =>
            {
                control.GetAction("Roar End", 0)?.OnEnter();
                control.GetAction("Roar End", 2)?.OnEnter();
                ready = true;
            });
            control.RemoveTransition("Set Damage", "FINISHED");
        }

        private void RewriteStandStates(PlayMakerFSM control)
        {
            control.RemoveAction("Stand", 2);
            control.RemoveAction("Stand", 1);
            control.RemoveTransition("Stand", "FINISHED");
            control.RemoveTransition("Stand", "TOOK DAMAGE");
        }

        private void RewriteRunStates(PlayMakerFSM control)
        {
            GameObject gameObject = control.transform.Find("Audio Spawn Point").gameObject;
            var runAnticAudio = control.GetAction<AudioPlayerOneShot>("Run Antic", 1);
            if (runAnticAudio != null)
            {
                runAnticAudio.spawnPoint = gameObject;
            }
            control.RemoveAction("Run", 7);
            control.RemoveAction("Run", 6);
            control.RemoveAction("Run", 5);
            control.RemoveAction("Run", 4);
            control.RemoveAction("Run", 3);
            control.RemoveAction("Run", 2);
            control.RemoveAction("Run", 0);
            control.RemoveTransition("Run", "FINISHED");
            control.RemoveTransition("Run", "TOOK DAMAGE");
        }

        private void RewriteJumpStates(PlayMakerFSM control)
        {
            GameObject gameObject = control.transform.Find("Audio Spawn Point").gameObject;
            var jumpAudio = control.GetAction<AudioPlayerOneShot>("Jump", 1);
            if (jumpAudio != null)
            {
                jumpAudio.spawnPoint = gameObject;
            }
            control.RemoveAction("Jump", 6);
            control.RemoveAction("Jump", 5);
            control.RemoveAction("Jump", 4);
            control.RemoveAction("Jump", 3);
            control.InsertCustomAction("Jump", () =>
            {
                var jumpVoice = control.GetAction<AudioPlayerOneShot>("Jump", 2);
                if (jumpVoice == null) return;
                if (HeroController.instance.cState.jumping)
                {
                    jumpVoice.volume = 1f;
                }
                else
                {
                    jumpVoice.volume = 0f;
                }
            }, 0);
            control.RemoveTransition("Jump", "FINISHED");
        }

        private void UpdateShockWave(PlayMakerFSM control)
        {
            GameObject value = control.FsmVariables.FindFsmGameObject("Shockwave")?.Value;
            if (value == null) return;

            while (waveQueue.Count > 3)
            {
                if (waveQueue[0] != null)
                {
                    UnityEngine.Object.Destroy(waveQueue[0]);
                }
                waveQueue.RemoveAt(0);
            }
            waveQueue.Add(value);
            IZote.instance.Log("Current number of waves is " + waveQueue.Count + ".");
            value.transform.SetPositionY(control.transform.position.y - 4f);

            PlayMakerFSM spawn = FSMUtility.LocateMyFSM(value, "Spawn");
            if (spawn == null) return;

            spawn.AddCustomAction("Spawn", () =>
            {
                GameObject spurt = spawn.FsmVariables.FindFsmGameObject("Spurt")?.Value;
                if (spurt == null) return;
                spurt.RemoveComponent<DamageHero>();
                DamageEnemies damageEnemies = spurt.AddComponent<DamageEnemies>();
                PlayMakerFSM slashFsm = FSMUtility.LocateMyFSM(
                    HeroController.instance.gameObject.Find("Attacks").Find("Slash"),
                    "damages_enemy");
                damageEnemies.attackType = AttackTypes.Spell;
                damageEnemies.circleDirection = slashFsm.FsmVariables.GetFsmBool("circleDirection").Value;
                damageEnemies.damageDealt = slashFsm.FsmVariables.GetFsmInt("damageDealt").Value;
                damageEnemies.direction = slashFsm.FsmVariables.GetFsmFloat("direction").Value;
                damageEnemies.ignoreInvuln = slashFsm.FsmVariables.GetFsmBool("Ignore Invuln").Value;
                damageEnemies.magnitudeMult = slashFsm.FsmVariables.GetFsmFloat("magnitudeMult").Value;
                damageEnemies.moveDirection = slashFsm.FsmVariables.GetFsmBool("moveDirection").Value;
                damageEnemies.specialType = (SpecialTypes)slashFsm.FsmVariables.GetFsmInt("Special Type").Value;
            });
        }

        private void RewriteLandStates(PlayMakerFSM control)
        {
            ReplaceSpawnActionWithHack(control, "Land Waves", 0);
            ReplaceSpawnActionWithHack(control, "Land Waves", 6);

            control.InsertCustomAction("Land Waves", () =>
            {
                UpdateShockWave(control);
            }, 9);
            control.InsertCustomAction("Land Waves", () =>
            {
                UpdateShockWave(control);
            }, 3);

            GameObject gameObject = control.transform.Find("Audio Spawn Point").gameObject;
            var landAudio = control.GetAction<AudioPlayerOneShotSingle>("Land Normal", 3);
            if (landAudio != null)
            {
                landAudio.spawnPoint = gameObject;
            }
            control.RemoveAction("Land Normal", 4);
            control.RemoveAction("Land Normal", 1);
            control.AddCustomAction("Land Normal", () =>
            {
                GameObject slamEffect = control.gameObject.Find("Slam Effect");
                if (slamEffectNew != null)
                {
                    UnityEngine.Object.Destroy(slamEffectNew);
                }
                if (slamEffect != null)
                {
                    slamEffectNew = UnityEngine.Object.Instantiate(slamEffect);
                    slamEffectNew.transform.localPosition = slamEffect.transform.position;
                    slamEffectNew.transform.localScale = slamEffect.transform.lossyScale;
                    slamEffectNew.SetActive(true);
                    slamEffectNew.name = "Slam Effect New";
                }
            });
            control.RemoveTransition("Land Normal", "FINISHED");
            control.AddTransition("Land Normal", "FINISHED", "Stand");

            GameObject origSlam = control.gameObject.Find("Slam Effect");
            if (origSlam != null)
            {
                origSlam.transform.localPosition = new Vector3(-0.39f, -2.8f, 0.01f);
            }
        }

        private void RewriteStompStates(PlayMakerFSM control)
        {
            control.RemoveAction("Stomp", 4);
            control.RemoveAction("Stomp", 3);
            control.RemoveAction("Stomp", 2);
            control.RemoveAction("Stomp", 1);
        }

        private void RewriteSlashStates(PlayMakerFSM control)
        {
            GameObject stompHit = control.gameObject.Find("Stomp Hit");
            stompHit.layer = LayerMask.NameToLayer("Attack");
            stompHit.RemoveComponent<DamageHero>();
            stompHit.AddComponent<DamageEnemies>();

            var setScaleL = control.GetAction<SetScale>("Slash Waves L", 3);
            if (setScaleL != null) setScaleL.x = 4f;

            var setScaleR = control.GetAction<SetScale>("Slash Waves R", 3);
            if (setScaleR != null) setScaleR.x = 4f;

            ReplaceSpawnActionWithHack(control, "Slash Waves L", 0);
            ReplaceSpawnActionWithHack(control, "Slash Waves L", 6);
            ReplaceSpawnActionWithHack(control, "Slash Waves R", 0);
            ReplaceSpawnActionWithHack(control, "Slash Waves R", 6);

            control.InsertCustomAction("Slash Waves L", () =>
            {
                UpdateShockWave(control);
            }, 9);
            control.InsertCustomAction("Slash Waves L", () =>
            {
                UpdateShockWave(control);
            }, 3);
            control.InsertCustomAction("Slash Waves R", () =>
            {
                UpdateShockWave(control);
            }, 9);
            control.InsertCustomAction("Slash Waves R", () =>
            {
                UpdateShockWave(control);
            }, 3);

            control.RemoveAction("Stomp Slash", 4);
            control.RemoveAction("Stomp Slash", 3);
            control.RemoveAction("Stomp Slash", 2);
            control.InsertCustomAction("Stomp Slash", () =>
            {
                DamageEnemies component = stompHit.GetComponent<DamageEnemies>();
                PlayMakerFSM playMakerFSM = FSMUtility.LocateMyFSM(
                    HeroController.instance.gameObject.Find("Attacks").Find("Slash"),
                    "damages_enemy");
                component.attackType = (AttackTypes)playMakerFSM.FsmVariables.GetFsmInt("attackType").Value;
                component.circleDirection = playMakerFSM.FsmVariables.GetFsmBool("circleDirection").Value;
                component.damageDealt = (int)((float)playMakerFSM.FsmVariables.GetFsmInt("damageDealt").Value * 2.5f);
                component.direction = playMakerFSM.FsmVariables.GetFsmFloat("direction").Value;
                component.ignoreInvuln = playMakerFSM.FsmVariables.GetFsmBool("Ignore Invuln").Value;
                component.magnitudeMult = playMakerFSM.FsmVariables.GetFsmFloat("magnitudeMult").Value;
                component.moveDirection = playMakerFSM.FsmVariables.GetFsmBool("moveDirection").Value;
                component.specialType = (SpecialTypes)playMakerFSM.FsmVariables.GetFsmInt("Special Type").Value;
            }, 0);

            control.RemoveTransition("Slash End", "FINISHED");
            control.AddTransition("Slash End", "FINISHED", "Stand");
        }

        private void RewriteChargeStates(PlayMakerFSM control)
        {
            GameObject chargeHit = control.gameObject.Find("Charge Hit");
            chargeHit.layer = LayerMask.NameToLayer("Attack");
            chargeHit.RemoveComponent<DamageHero>();
            chargeHit.AddComponent<DamageEnemies>();

            GameObject gameObject = control.transform.Find("Audio Spawn Point").gameObject;
            var chargeAnticAudio = control.GetAction<AudioPlayerOneShotSingle>("Charge Antic", 3);
            if (chargeAnticAudio != null)
            {
                chargeAnticAudio.spawnPoint = gameObject;
            }
            control.RemoveAction("Charge Antic", 2);
            control.RemoveAction("Charge Antic", 1);
            control.AddCustomAction("Charge Antic", () =>
            {
                DamageEnemies component = chargeHit.GetComponent<DamageEnemies>();
                PlayMakerFSM playMakerFSM = FSMUtility.LocateMyFSM(
                    HeroController.instance.gameObject.Find("Attacks").Find("Slash"),
                    "damages_enemy");
                component.attackType = (AttackTypes)playMakerFSM.FsmVariables.GetFsmInt("attackType").Value;
                component.circleDirection = playMakerFSM.FsmVariables.GetFsmBool("circleDirection").Value;
                component.damageDealt = playMakerFSM.FsmVariables.GetFsmInt("damageDealt").Value;
                component.direction = playMakerFSM.FsmVariables.GetFsmFloat("direction").Value;
                component.ignoreInvuln = playMakerFSM.FsmVariables.GetFsmBool("Ignore Invuln").Value;
                component.magnitudeMult = playMakerFSM.FsmVariables.GetFsmFloat("magnitudeMult").Value;
                component.moveDirection = playMakerFSM.FsmVariables.GetFsmBool("moveDirection").Value;
                component.specialType = (SpecialTypes)playMakerFSM.FsmVariables.GetFsmInt("Special Type").Value;
            });

            control.RemoveAction("Charge Start", 7);
            control.RemoveAction("Charge Start", 6);
            control.RemoveAction("Charge Start", 5);
            control.RemoveAction("Charge Start", 0);
            control.RemoveTransition("Charge Start", "FINISHED");
            control.RemoveTransition("Charge Start", "L");
            control.RemoveTransition("Charge Start", "R");
            control.RemoveTransition("Charge Start", "FAIL");
        }

        private void RewriteDashStates(PlayMakerFSM control)
        {
            var animAct = control.GetAction<Tk2dPlayAnimationWithEvents>("Stomp Shift L", 3);
            if (animAct != null)
            {
                animAct.animationCompleteEvent = null;
            }
            control.RemoveAction("Stomp Shift L", 2);
            control.RemoveAction("Stomp Shift L", 1);
            control.RemoveAction("Stomp Shift L", 0);
        }

        private void RewriteSpitStates(PlayMakerFSM control)
        {
            control.RemoveAction("Spit Antic", 6);
            control.RemoveAction("Spit Antic", 5);
            control.RemoveAction("Spit Antic", 3);
            control.RemoveAction("Spit Antic", 2);
            control.RemoveAction("Spit Antic", 1);
            control.RemoveAction("Spit Antic", 0);
            control.RemoveTransition("Spit Antic", "FINISHED");
            control.AddTransition("Spit Antic", "FINISHED", "Spit L");

            control.RemoveAction("Spit L", 7);
            control.RemoveAction("Spit L", 1);
            control.RemoveAction("Spit L", 0);
            control.InsertCustomAction("Spit L", () =>
            {
                GameObject zoteling = UnityEngine.Object.Instantiate(prefabs["Ordeal Zoteling"]);
                PlayMakerFSM fsm = FSMUtility.LocateMyFSM(zoteling, "Control");
                IZote.instance.Log(string.Concat("Upgrading FSM: ", fsm.gameObject.name, " - ", fsm.FsmName, "."));

                fsm.AddTransition("Dormant", "FINISHED", "Ball");
                fsm.RemoveAction("Ball", 2);
                fsm.AddCustomAction("Reset", () =>
                {
                    UnityEngine.Object.Destroy(fsm.gameObject);
                });

                IZote.instance.Log(string.Concat("Upgraded FSM: ", fsm.gameObject.name, " - ", fsm.FsmName, "."));
                control.FsmVariables.FindFsmGameObject("Zoteling").Value = zoteling;

                UnityEngine.Object.Destroy(zoteling.GetComponent<DamageHero>());
                UnityEngine.Object.Destroy(zoteling.GetComponent<EnemyDeathEffectsUninfected>());
                UnityEngine.Object.Destroy(zoteling.GetComponent<EnemyHitEffectsUninfected>());
                UnityEngine.Object.Destroy(zoteling.GetComponent<HealthManager>());
                UnityEngine.Object.Destroy(zoteling.GetComponent<EnemyDreamnailReaction>());

                zoteling.layer = LayerMask.NameToLayer("Attack");
                zoteling.GetComponent<BoxCollider2D>().isTrigger = true;
                DamageEnemies damageEnemies = zoteling.AddComponent<DamageEnemies>();
                PlayMakerFSM playMakerFSM = FSMUtility.LocateMyFSM(
                    HeroController.instance.gameObject.Find("Attacks").Find("Slash"),
                    "damages_enemy");

                damageEnemies.attackType = AttackTypes.Spell;
                damageEnemies.circleDirection = playMakerFSM.FsmVariables.GetFsmBool("circleDirection").Value;
                damageEnemies.damageDealt = playMakerFSM.FsmVariables.GetFsmInt("damageDealt").Value;
                damageEnemies.direction = playMakerFSM.FsmVariables.GetFsmFloat("direction").Value;
                damageEnemies.ignoreInvuln = playMakerFSM.FsmVariables.GetFsmBool("Ignore Invuln").Value;
                damageEnemies.magnitudeMult = playMakerFSM.FsmVariables.GetFsmFloat("magnitudeMult").Value;
                damageEnemies.moveDirection = playMakerFSM.FsmVariables.GetFsmBool("moveDirection").Value;
                damageEnemies.specialType = (SpecialTypes)playMakerFSM.FsmVariables.GetFsmInt("Special Type").Value;

                summonQueue.Add(zoteling);
                if (summonQueue.Count > 2)
                {
                    if (summonQueue[0] != null)
                    {
                        UnityEngine.Object.Destroy(summonQueue[0]);
                    }
                    summonQueue.RemoveAt(0);
                }

                Func<GameObject> getTrackingEnemy = () =>
                {
                    if (currentEnemy == null || !currentEnemy.activeInHierarchy)
                    {
                        foreach (GameObject allGameObject in zoteling.scene.GetAllGameObjects())
                        {
                            HealthManager[] componentsInChildren = allGameObject.GetComponentsInChildren<HealthManager>();
                            foreach (HealthManager healthManager in componentsInChildren)
                            {
                                if (healthManager != null && healthManager.hp > 0)
                                {
                                    currentEnemy = healthManager.gameObject;
                                    return currentEnemy;
                                }
                            }
                        }
                        return HeroController.instance.gameObject;
                    }
                    return currentEnemy;
                };

                fsm.InsertCustomAction("Buzzer Chase", () =>
                {
                    var chase = fsm.GetAction<ChaseObject>("Buzzer Chase", 2);
                    if (chase != null && chase.target != null)
                    {
                        chase.target.Value = getTrackingEnemy();
                    }
                }, 0);

                fsm.InsertCustomAction("Dir", () =>
                {
                    var checkDir = fsm.GetAction<CheckTargetDirection>("Dir", 1);
                    if (checkDir != null && checkDir.target != null)
                    {
                        checkDir.target.Value = getTrackingEnemy();
                    }
                }, 0);

                var choiceRand = fsm.GetAction<SendRandomEvent>("Choice", 3);
                if (choiceRand != null && choiceRand.weights != null && choiceRand.weights.Length > 1)
                {
                    choiceRand.weights[1] = 0f;
                }
            }, 0);

            control.RemoveTransition("Spit Recover", "FINISHED");
            control.AddTransition("Spit Recover", "FINISHED", "Stand");
        }

        public void Enter()
        {
            GameObject gameObject = HeroController.instance.gameObject;
            GameObject gameObject2 = UnityEngine.Object.Instantiate(greyPrinceTemplate, gameObject.transform);
            gameObject2.SetActive(true);
            gameObject2.name = "Grey Prince";
            gameObject2.transform.localScale = new Vector3(-1f, 1f, 1f);

            UnityEngine.Object.Destroy(FSMUtility.LocateMyFSM(gameObject2, "Constrain X"));
            UnityEngine.Object.Destroy(gameObject2.GetComponent<DamageHero>());
            UnityEngine.Object.Destroy(gameObject2.GetComponent<Rigidbody2D>());
            UnityEngine.Object.Destroy(gameObject2.GetComponent<EnemyDeathEffectsUninfected>());
            UnityEngine.Object.Destroy(gameObject2.GetComponent<EnemyHitEffectsUninfected>());
            UnityEngine.Object.Destroy(gameObject2.GetComponent<HealthManager>());
            UnityEngine.Object.Destroy(gameObject2.GetComponent<EnemyDreamnailReaction>());

            GameObject gameObject3 = new GameObject();
            gameObject3.name = "Audio Spawn Point";
            gameObject3.transform.parent = gameObject2.transform;
            gameObject3.transform.localPosition = new Vector3(0f, 1f, 0f);

            PlayMakerFSM playMakerFSM = FSMUtility.LocateMyFSM(gameObject2, "Control");
            RewriteInitStates(playMakerFSM);
            RewriteStandStates(playMakerFSM);
            RewriteRunStates(playMakerFSM);
            RewriteJumpStates(playMakerFSM);
            RewriteLandStates(playMakerFSM);
            RewriteStompStates(playMakerFSM);
            RewriteSlashStates(playMakerFSM);
            RewriteChargeStates(playMakerFSM);
            RewriteDashStates(playMakerFSM);
            RewriteSpitStates(playMakerFSM);

            FsmState[] fsmStates = playMakerFSM.FsmStates;
            if (fsmStates != null)
            {
                foreach (FsmState state in fsmStates)
                {
                    if (state == null) continue;
                    FsmState capturedState = state;
                    capturedState.AddCustomAction(() =>
                    {
                        IZote.instance.Log("Leaving state " + capturedState.Name + ".");
                    });
                }
            }

            ready = false;
        }

        public void Exit()
        {
            if (HeroController.instance != null && HeroController.instance.gameObject != null)
            {
                GameObject gameObject = HeroController.instance.gameObject;
                Transform transform = gameObject.transform.Find("Grey Prince");
                if (transform != null)
                {
                    UnityEngine.Object.Destroy(transform.gameObject);
                }
            }
            ready = false;
        }
    }
}
