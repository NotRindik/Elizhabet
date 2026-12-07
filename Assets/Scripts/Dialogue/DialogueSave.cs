using DIALOGUE;

public class DialogueSave : JsonSaveModule
{
    public override string Key => "Dialogue";

    public override SaveFile Capture() => ToFile(VariableStore.CaptureState());

    public override void Load(string path) => VariableStore.RestoreState(DeserializeOrDefault<VariableStoreData>(path));

    public override void ClearData() => VariableStore.RestoreState(new VariableStoreData());
}
