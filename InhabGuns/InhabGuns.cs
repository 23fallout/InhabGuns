using HarmonyLib;
using OWML.Common;
using OWML.ModHelper;
using System.Reflection;
using UnityEngine;

namespace InhabGuns
{
    public class InhabGuns : ModBehaviour
    {
        public static InhabGuns Instance;

        public AudioClip FireClip;

        public static float PendingHeal;
        public static float LastHitTime;
        public float RegenDelay = 8f;
        public float RegenPerSecond = 10f;

        private void Awake()
        {
            Instance = this;
            new Harmony("23f.InhabGuns").PatchAll(Assembly.GetExecutingAssembly());
        }

        private void Start()
        {
            string clipPath = System.IO.Path.Combine(ModHelper.Manifest.ModFolderPath, "fire.wav");
            ModHelper.Console.WriteLine("looking for " + clipPath + ", exists: " + System.IO.File.Exists(clipPath));

            try
            {
                FireClip = ModHelper.Assets.GetAudio("fire.wav");
                ModHelper.Console.WriteLine("fire.wav loaded, length " + FireClip.length);
            }
            catch (System.Exception e)
            {
                ModHelper.Console.WriteLine("fire.wav failed: " + e.Message);
            }
        }

        private void Update()
        {
            if (PendingHeal <= 0f || Time.time - LastHitTime < RegenDelay)
            {
                return;
            }

            if (Locator.GetPlayerBody() == null || PlayerState.IsDead())
            {
                return;
            }

            PlayerResources resources = Locator.GetPlayerBody().GetComponent<PlayerResources>();
            if (resources == null)
            {
                return;
            }

            float step = Mathf.Min(PendingHeal, RegenPerSecond * Time.deltaTime);
            Traverse healthField = Traverse.Create(resources).Field("_currentHealth");
            healthField.SetValue(Mathf.Min(healthField.GetValue<float>() + step, 100f));
            PendingHeal -= step;
        }

        public AudioClip GetFireClip()
        {
            if (FireClip != null)
            {
                return FireClip;
            }

            string path = System.IO.Path.Combine(ModHelper.Manifest.ModFolderPath, "fire.wav");

            try
            {
                FireClip = ModHelper.Assets.GetAudio("fire.wav");
            }
            catch (System.Exception e)
            {
            }

            return FireClip;
        }

    }
}