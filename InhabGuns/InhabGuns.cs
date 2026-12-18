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
       // public float RegenDelay = 8f;
        //public float RegenPerSecond = 10f;

        private float _lastHealth = 100f;

        private void Awake()
        {
            Instance = this;
            new Harmony("23f.InhabGuns").PatchAll(Assembly.GetExecutingAssembly());
        }

        private void Start()
        {
            string clipPath = System.IO.Path.Combine(ModHelper.Manifest.ModFolderPath, "fire.wav");

            try
            {
                FireClip = ModHelper.Assets.GetAudio("fire.wav");
            }
            catch (System.Exception e)
            {
            }
        }

        private void Update()
        {
            if (Locator.GetPlayerBody() == null)
            {
                return;
            }

            PlayerResources resources = Locator.GetPlayerBody().GetComponent<PlayerResources>();
            if (resources == null)
            {
                return;
            }

            float health = Traverse.Create(resources).Field("_currentHealth").GetValue<float>();
            if (health > _lastHealth + 0.01f)
            {
                PendingHeal = 0f;
            }

            _lastHealth = health;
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