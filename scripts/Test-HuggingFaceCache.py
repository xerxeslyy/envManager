from pathlib import Path
from huggingface_hub import hf_hub_download
from safetensors import safe_open
source = Path(r"C:\Users\ROG\.cache\huggingface.envmanager-backup-59bc00f24bd9")
target = Path(r"F:\admin\env\models\huggingface")
relative = Path("hub/models--meta-llama--Meta-Llama-3-8B-Instruct/snapshots/8afb486c1db24fe5011ec46dfbe5b5dccdb575c2")
assert (source / relative).readlink() == (target / relative).readlink(), "legacy link changed"
print("Legacy Llama link was already dangling in original cache; preserved unchanged.")
model = hf_hub_download("nvidia/Kimodo-SOMA-RP-v1.1", "model.safetensors", cache_dir=str(target / "hub"), local_files_only=True)
with safe_open(model, framework="pt", device="cpu") as f:
    keys=list(f.keys())
    assert keys
    print("Offline cache lookup and safetensors validation:", len(keys), "tensors", f.get_slice(keys[0]).get_shape())
