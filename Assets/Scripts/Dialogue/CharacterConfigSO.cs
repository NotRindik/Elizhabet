using Sirenix.OdinInspector;
using UnityEngine;

namespace CHARACTERS
{
    [CreateAssetMenu(fileName = "Character Configuration Asset", menuName = "Dialogue System/Character Configuration Asset")]
    public class CharacterConfigSO : ScriptableObject
    {
        [FolderPath(RequireExistingPath = true)]
        public string charactersFolder = "Assets/Resources/SO/Characters";

        [ReadOnly]
        public CharacterSO[] characters = new CharacterSO[0];

        public CharacterSO GetConfig(string characterName)
        {
            for (int i = 0; i < characters.Length; i++)
            {
                if (characters[i] && characters[i].Matches(characterName))
                    return characters[i];
            }

            return null;
        }
    }
}
