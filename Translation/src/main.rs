//! One offline worker per job. JSON lines keep cue boundaries independent of punctuation.
use anyhow::Result;
use candle_core::{Device, Tensor};
use candle_transformers::models::quantized_t5::{Config, T5ForConditionalGeneration, VarBuilder};
use std::{
    env,
    io::{self, BufRead, Write},
    path::PathBuf,
};
use tokenizers::Tokenizer;

fn main() -> Result<()> {
    let mut args = env::args_os().skip(1);
    let dir = PathBuf::from(args.next().expect("model directory"));
    let target = args.next().expect("target language").into_string().unwrap();
    let tokenizer = Tokenizer::from_file(dir.join("tokenizer.json")).map_err(anyhow::Error::msg)?;
    let config: Config = serde_json::from_str(include_str!("../config.json"))?;
    let device = Device::Cpu;
    let weights = VarBuilder::from_gguf(dir.join("model-q4k.gguf"), &device)?;
    let mut model = T5ForConditionalGeneration::load(weights, &config)?;
    let mut out = io::stdout().lock();
    for line in io::stdin().lock().lines() {
        let text: String = serde_json::from_str(&line?)?;
        let input = tokenizer
            .encode(format!("<2{target}> {text}"), true)
            .map_err(anyhow::Error::msg)?;
        // A failed context window must not end a long-running job. The host
        // retries with smaller pieces or keeps the verified individual lines.
        if input.len() > 512 {
            writeln!(out, "null")?;
            out.flush()?;
            continue;
        }
        model.clear_kv_cache();
        let encoded = model.encode(&Tensor::new(input.get_ids(), &device)?.unsqueeze(0)?)?;
        let mut token = config.decoder_start_token_id.unwrap_or(config.pad_token_id) as u32;
        let mut generated = Vec::new();
        let limit = (input.len() * 4 + 24).min(512);
        for _ in 0..limit {
            let logits = model.decode(&Tensor::new(&[[token]], &device)?, &encoded)?;
            token = logits.argmax(1)?.get(0)?.to_scalar::<u32>()?;
            if token == config.eos_token_id as u32 {
                break;
            }
            generated.push(token);
        }
        if generated.len() == limit {
            writeln!(out, "null")?;
            out.flush()?;
            continue;
        }
        let result = tokenizer
            .decode(&generated, true)
            .map_err(anyhow::Error::msg)?;
        writeln!(out, "{}", serde_json::to_string(result.trim())?)?;
        out.flush()?;
    }
    Ok(())
}
