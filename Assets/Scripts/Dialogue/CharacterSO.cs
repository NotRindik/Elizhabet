using TMPro;
using UnityEngine;

namespace CHARACTERS
{
    public enum CharacterLanguage
    {
        Readable,
        Galactic
    }

    [CreateAssetMenu(fileName = "New Character", menuName = "Dialogue System/Character")]
    public class CharacterSO : ScriptableObject
    {
        [SerializeField] private string characterName;
        public string alias;

        public Color nameColor = Color.white;
        public Color dialogueColor = Color.white;

        public TMP_FontAsset nameFont;
        public TMP_FontAsset dialogueFont;

        public float nameFontScale = 1f;
        public float dialogueFontScale = 1f;

        public EventSound voice;

        public CharacterLanguage language = CharacterLanguage.Readable;

        public bool showName = true;
        public string nameConcept;
        public Sprite portrait;
        public bool showBorder = true;

        public string CharacterName => string.IsNullOrEmpty(characterName) ? name : characterName;

        public bool Matches(string value)
        {
            if (string.IsNullOrEmpty(value)) return false;
            return string.Equals(value, CharacterName, System.StringComparison.OrdinalIgnoreCase)
                || (!string.IsNullOrEmpty(alias) && string.Equals(value, alias, System.StringComparison.OrdinalIgnoreCase));
        }
    }
}
