using System;
using UnityEngine;

[CreateAssetMenu(fileName = "CloudSkin", menuName = "Braid Replica/Background/Cloud Skin")]
public sealed class CloudSkin : ScriptableObject
{
    [SerializeField] private string skinName = "Skin02";
    [SerializeField] private Sprite[] sprites = Array.Empty<Sprite>();

    public string SkinName => skinName;
    public Sprite[] Sprites => sprites ?? Array.Empty<Sprite>();
    public int SpriteCount => Sprites.Length;

#if UNITY_EDITOR
    public void Configure(string displayName, Sprite[] skinSprites)
    {
        skinName = displayName;
        sprites = skinSprites ?? Array.Empty<Sprite>();
    }
#endif
}
