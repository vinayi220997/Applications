# Writes a tiny random-weight Llama model in GGUF so a real llama.cpp server can load and run it (output is gibberish).
import sys, numpy as np, gguf

out = sys.argv[1]
def bytes_to_unicode():
    bs = list(range(ord("!"), ord("~") + 1)) + list(range(ord("¡"), ord("¬") + 1)) + list(range(ord("®"), ord("ÿ") + 1))
    cs = bs[:]; n = 0
    for b in range(256):
        if b not in bs: bs.append(b); cs.append(256 + n); n += 1
    return [chr(c) for c in cs]
toks = bytes_to_unicode() + ["Ġt", "he", "<|endoftext|>"]
merges = ["Ġ t", "h e"]
V, D, L, H, FF = len(toks), 64, 2, 4, 128
w = gguf.GGUFWriter(out, "llama")
w.add_name("Ledge Test Tiny Llama"); w.add_context_length(256); w.add_embedding_length(D); w.add_block_count(L)
w.add_feed_forward_length(FF); w.add_head_count(H); w.add_head_count_kv(H); w.add_rope_dimension_count(D // H)
w.add_layer_norm_rms_eps(1e-5); w.add_file_type(0); w.add_vocab_size(V)
w.add_tokenizer_model("gpt2"); w.add_tokenizer_pre("default")
w.add_token_list(toks); w.add_token_types([1] * V); w.add_token_merges(merges)
w.add_bos_token_id(V - 1); w.add_eos_token_id(V - 1)
w.add_chat_template("{% for m in messages %}{{ m['role'] }}: {{ m['content'] }}\n{% endfor %}assistant:")
rng = np.random.default_rng(1)
def t(name, *shape): w.add_tensor(name, (rng.standard_normal(shape) * 0.05).astype(np.float32))
t("token_embd.weight", V, D)
for i in range(L):
    w.add_tensor(f"blk.{i}.attn_norm.weight", np.ones(D, np.float32)); w.add_tensor(f"blk.{i}.ffn_norm.weight", np.ones(D, np.float32))
    for n in ["attn_q", "attn_k", "attn_v", "attn_output"]: t(f"blk.{i}.{n}.weight", D, D)
    t(f"blk.{i}.ffn_gate.weight", FF, D); t(f"blk.{i}.ffn_up.weight", FF, D); t(f"blk.{i}.ffn_down.weight", D, FF)
w.add_tensor("output_norm.weight", np.ones(D, np.float32)); t("output.weight", V, D)
w.write_header_to_file(); w.write_kv_data_to_file(); w.write_tensors_to_file(); w.close()
print("ok", out)
