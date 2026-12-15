//! Windows 11 inbox `winsqlite3.dll` (`3.53.4`) WAL-backed user phrase, learned bigram,
//! candidate override, and cross-process epoch store (resolves `DEF-002`).

use std::collections::{BTreeMap, HashMap, HashSet};
use std::fs;
use std::path::{Path, PathBuf};
use std::sync::atomic::{AtomicU64, Ordering};
use std::sync::Arc;

use crate::cantonese::{
    cantonese_qstring_to_user_reading, is_cantonese_qstring, lookup_cantonese_readings,
    parse_user_cantonese_qstring, split_jyutping_syllable,
};
use crate::klm::LexiconStore;
use crate::mandarin::{
    is_single_syllable_key, parse_validated_reading_qstring, qstring_to_bpmf_reading,
    BopomofoSyllable,
};
use crate::win_ffi::{SqliteDb, StepResult};

/// Formats an internal user-phrase / exclusion `qstring` for PhraseBridge UI and `MJSR` export:
/// Cantonese `"@C:m-goi-saai"` -> `"粵:m,goi,saai"`, `"@CA:mgs"` -> `"粵簡:mgs"`;
/// Mandarin 2N-byte Bopomofo -> `"ㄋㄧˇ,ㄏㄠˇ"`. Never falls through to Mandarin on `@C*:` keys.
pub fn qstring_to_user_reading(qstring: &str) -> String {
    if let Some(canto) = cantonese_qstring_to_user_reading(qstring) {
        return canto;
    }
    if is_cantonese_qstring(qstring) {
        return String::new();
    }
    qstring_to_bpmf_reading(qstring)
}

/// Validates and encodes a user-entered Mandarin Bopomofo OR Cantonese (Yale/Jyutping/SidneyLau/EduHK)
/// reading into its canonical `user_unigrams.qstring` key.
pub fn parse_validated_user_reading_qstring(
    reading: &str,
    expected_syllables: usize,
    enforce_count: bool,
) -> Option<String> {
    if let Some(bpmf) = parse_validated_reading_qstring(reading, expected_syllables, enforce_count) {
        return Some(bpmf);
    }
    parse_user_cantonese_qstring(reading, expected_syllables, enforce_count)
}

static IMPORT_TMP_SEQ: AtomicU64 = AtomicU64::new(1);

#[derive(Debug, Clone, PartialEq, Eq)]
pub struct GenericOrderEntry {
    pub candidate: String,
    pub use_count: u32,
    pub last_seq: i64,
}

#[derive(Debug, Clone, Default)]
pub struct UserLearningCache {
    pub data_version: i64,
    pub unigrams: BTreeMap<String, Vec<(String, f32, f32)>>,
    pub bigrams: HashMap<(String, String, String), f32>,
    pub overrides: HashMap<String, String>,
    pub exclusions: HashSet<(String, String)>,
    pub generic_orders: HashMap<(String, String), Vec<GenericOrderEntry>>,
    pub generic_next_seq: i64,
    pub candidate_freqs: HashMap<String, HashMap<String, (i64, i64)>>,
    pub freq_next_seq: i64,
    pub dirty_bigrams: Vec<(String, String, String, f32)>,
    pub dirty_overrides: Vec<(String, String)>,
    pub dirty_generic_orders: Vec<(String, String, String, u32, i64)>,
    pub dirty_candidate_freqs: Vec<(String, String, i64, i64)>,
}

fn sort_generic_order_bucket(list: &mut Vec<GenericOrderEntry>) {
    list.sort_by(|a, b| {
        b.use_count
            .cmp(&a.use_count)
            .then_with(|| b.last_seq.cmp(&a.last_seq))
            .then_with(|| a.candidate.cmp(&b.candidate))
    });
}

fn bump_generic_order_in_memory(
    cache: &mut UserLearningCache,
    module_id: &str,
    query_key: &str,
    candidate: &str,
    delta: u32,
    seq: i64,
) {
    let list = cache
        .generic_orders
        .entry((module_id.to_string(), query_key.to_string()))
        .or_default();
    if let Some(existing) = list.iter_mut().find(|e| e.candidate == candidate) {
        existing.use_count = existing.use_count.saturating_add(delta.max(1));
        existing.last_seq = existing.last_seq.max(seq);
    } else {
        list.push(GenericOrderEntry {
            candidate: candidate.to_string(),
            use_count: delta.max(1),
            last_seq: seq,
        });
    }
    sort_generic_order_bucket(list);
}

pub fn open_or_init_user_phrase_db(path: &Path, busy_timeout_ms: i32) -> Result<SqliteDb, String> {
    if path.as_os_str().is_empty() || path.is_dir() {
        return Err("invalid user phrase DB path".to_string());
    }
    if let Some(parent) = path.parent() {
        if !parent.as_os_str().is_empty() {
            fs::create_dir_all(parent).map_err(|e| format!("create dir failed: {e}"))?;
        }
    }
    let path_str = path.to_str().ok_or_else(|| "non-UTF-8 path".to_string())?;
    let db = SqliteDb::open_readwrite_create(path_str)?;
    db.busy_timeout(busy_timeout_ms);
    db.enable_wal_or_fallback();

    // Schema init verifies the file is actually a valid SQLite database (rejects corrupt headers).
    db.execute(
        "CREATE TABLE IF NOT EXISTS user_unigrams (qstring TEXT, current TEXT, probability REAL, backoff REAL);",
    )?;
    db.execute(
        "CREATE INDEX IF NOT EXISTS user_unigrams_index ON user_unigrams (qstring);",
    )?;
    db.execute(
        "CREATE TABLE IF NOT EXISTS user_bigram_cache (qstring TEXT, previous TEXT, current TEXT, probability REAL);",
    )?;
    db.execute(
        "CREATE TABLE IF NOT EXISTS user_candidate_override_cache (qstring TEXT, current TEXT);",
    )?;
    db.execute(
        "CREATE TABLE IF NOT EXISTS user_db_meta (key TEXT PRIMARY KEY, int_val INTEGER);",
    )?;
    db.execute(
        "CREATE TABLE IF NOT EXISTS generic_candidate_order (module_id TEXT NOT NULL, query_key TEXT NOT NULL, candidate TEXT NOT NULL, use_count INTEGER NOT NULL DEFAULT 1, last_seq INTEGER NOT NULL, PRIMARY KEY (module_id, query_key, candidate));",
    )?;
    // Idempotent in-place migration for pre-existing databases created before `use_count` existed.
    let _ = db.execute(
        "ALTER TABLE generic_candidate_order ADD COLUMN use_count INTEGER NOT NULL DEFAULT 1;",
    );
    db.execute(
        "CREATE INDEX IF NOT EXISTS generic_candidate_order_lookup ON generic_candidate_order (module_id, query_key, last_seq DESC);",
    )?;
    db.execute(
        "CREATE INDEX IF NOT EXISTS generic_candidate_order_freq_lookup ON generic_candidate_order (module_id, query_key, use_count DESC, last_seq DESC);",
    )?;
    db.execute(
        "CREATE TABLE IF NOT EXISTS user_phrase_exclusions (qstring TEXT NOT NULL, current TEXT NOT NULL, PRIMARY KEY (qstring, current));",
    )?;
    db.execute(
        "CREATE TABLE IF NOT EXISTS user_candidate_freq (qstring TEXT NOT NULL, candidate TEXT NOT NULL, use_count INTEGER NOT NULL, last_seq INTEGER NOT NULL, PRIMARY KEY (qstring, candidate));",
    )?;
    db.execute(
        "CREATE INDEX IF NOT EXISTS user_candidate_freq_lookup ON user_candidate_freq (qstring, use_count DESC, last_seq DESC);",
    )?;
    Ok(db)
}

pub fn read_data_version(db: &SqliteDb) -> i64 {
    if let Ok(mut st) = db.prepare("SELECT int_val FROM user_db_meta WHERE key = 'data_version' LIMIT 1") {
        if let Ok(StepResult::Row) = st.step() {
            return st.col_i64(0);
        }
    }
    0
}

fn bump_data_version_in_tx(db: &SqliteDb) -> Result<i64, String> {
    let next = read_data_version(db).saturating_add(1);
    let mut st = db.prepare(
        "INSERT OR REPLACE INTO user_db_meta (key, int_val) VALUES ('data_version', ?)",
    )?;
    st.bind_i64(1, next)?;
    st.step()?;
    Ok(next)
}

pub fn load_user_cache(path: &Path, busy_timeout_ms: i32) -> Result<UserLearningCache, String> {
    if path.as_os_str().is_empty() || path.is_dir() {
        return Err("invalid user phrase DB path".to_string());
    }
    if !path.exists() {
        return Ok(UserLearningCache::default());
    }
    let path_str = path.to_str().ok_or_else(|| "non-UTF-8 path".to_string())?;
    let db = SqliteDb::open_readonly(path_str)?;
    db.busy_timeout(busy_timeout_ms);

    // Query sqlite_master first to validate that the file is a real SQLite database (rejects corrupt headers)
    // without taking any write lock or running DDL during TSF Win+Space startup broadcasts.
    let has_meta = db.has_table("user_db_meta")?;
    let mut cache = UserLearningCache {
        data_version: if has_meta { read_data_version(&db) } else { 0 },
        ..Default::default()
    };

    if db.has_table("user_unigrams")? {
        let mut st = db.prepare("SELECT qstring, current, probability, backoff FROM user_unigrams")?;
        while st.step()? == StepResult::Row {
            let q = st.col_text(0);
            let c = st.col_text(1);
            let p = st.col_f64(2) as f32;
            let b = st.col_f64(3) as f32;
            if !q.is_empty() && !c.is_empty() {
                cache.unigrams.entry(q).or_default().push((c, p, b));
            }
        }
    }
    if db.has_table("user_bigram_cache")? {
        let mut st =
            db.prepare("SELECT qstring, previous, current, probability FROM user_bigram_cache")?;
        while st.step()? == StepResult::Row {
            let q = st.col_text(0);
            let prev = st.col_text(1);
            let curr = st.col_text(2);
            let prob = st.col_f64(3) as f32;
            let curr_q = q.rsplit(' ').next().unwrap_or(&q).to_string();
            if !prev.is_empty() && !curr_q.is_empty() && !curr.is_empty() {
                cache.bigrams.insert((prev, curr_q, curr), prob);
            }
        }
    }
    if db.has_table("user_candidate_override_cache")? {
        let mut st = db.prepare("SELECT qstring, current FROM user_candidate_override_cache")?;
        while st.step()? == StepResult::Row {
            let q = st.col_text(0);
            let curr = st.col_text(1);
            if !q.is_empty() && !curr.is_empty() {
                cache.overrides.insert(q, curr);
            }
        }
    }
    if db.has_table("generic_candidate_order")? {
        let mut st = db
            .prepare(
                "SELECT module_id, query_key, candidate, use_count, last_seq FROM generic_candidate_order ORDER BY use_count DESC, last_seq DESC",
            )
            .or_else(|_| {
                db.prepare(
                    "SELECT module_id, query_key, candidate, 1, last_seq FROM generic_candidate_order ORDER BY last_seq DESC",
                )
            })?;
        let mut max_seq: i64 = 0;
        while st.step()? == StepResult::Row {
            let mid = st.col_text(0);
            let qk = st.col_text(1);
            let cand = st.col_text(2);
            let cnt = st.col_i64(3).max(1).min(u32::MAX as i64) as u32;
            let seq = st.col_i64(4);
            if seq > max_seq {
                max_seq = seq;
            }
            if !mid.is_empty() && !qk.is_empty() && !cand.is_empty() {
                cache
                    .generic_orders
                    .entry((mid, qk))
                    .or_default()
                    .push(GenericOrderEntry {
                        candidate: cand,
                        use_count: cnt,
                        last_seq: seq,
                    });
            }
        }
        for list in cache.generic_orders.values_mut() {
            sort_generic_order_bucket(list);
        }
        cache.generic_next_seq = max_seq.saturating_add(1);
    }
    if db.has_table("user_phrase_exclusions")? {
        let mut st = db.prepare("SELECT qstring, current FROM user_phrase_exclusions")?;
        while st.step()? == StepResult::Row {
            let q = st.col_text(0);
            let cur = st.col_text(1);
            if !q.is_empty() && !cur.is_empty() {
                cache.exclusions.insert((q, cur));
            }
        }
    }
    if db.has_table("user_candidate_freq")? {
        let mut st =
            db.prepare("SELECT qstring, candidate, use_count, last_seq FROM user_candidate_freq")?;
        let mut max_seq: i64 = 0;
        while st.step()? == StepResult::Row {
            let q = st.col_text(0);
            let cand = st.col_text(1);
            let cnt = st.col_i64(2).max(1);
            let seq = st.col_i64(3).max(0);
            if seq > max_seq {
                max_seq = seq;
            }
            if !q.is_empty() && !cand.is_empty() {
                cache
                    .candidate_freqs
                    .entry(q)
                    .or_default()
                    .insert(cand, (cnt, seq));
            }
        }
        cache.freq_next_seq = max_seq.saturating_add(1);
    }
    Ok(cache)
}

/// Records a Generic `.cin` candidate selection so "Put recently chosen candidates in front"
/// moves `candidate` to index 0 for `(module_id, query_key)` immediately in-memory and across
/// processes via WAL `SmartMandarinUserData.db` + `data_version` epoch sync.
pub fn record_generic_candidate_choice(
    path: &Path,
    module_id: &str,
    query_key: &str,
    candidate: &str,
    cache: &mut UserLearningCache,
) {
    if module_id.is_empty() || query_key.is_empty() || candidate.is_empty() {
        return;
    }

    let seq = cache.generic_next_seq.max(1);
    cache.generic_next_seq = seq.saturating_add(1);
    bump_generic_order_in_memory(cache, module_id, query_key, candidate, 1, seq);

    let persist = (|| -> Result<(i64, i64, i64), String> {
        let db = open_or_init_user_phrase_db(path, 200)?;
        db.execute("BEGIN IMMEDIATE")?;
        let prev_disk_ver = read_data_version(&db);
        let res = (|| -> Result<(i64, i64), String> {
            let mut max_st =
                db.prepare("SELECT COALESCE(MAX(last_seq), 0) FROM generic_candidate_order")?;
            let mut disk_max = if max_st.step()? == StepResult::Row {
                max_st.col_i64(0)
            } else {
                0
            };
            drop(max_st);
            let mut ins = db.prepare(
                "INSERT INTO generic_candidate_order (module_id, query_key, candidate, use_count, last_seq) VALUES (?, ?, ?, ?, ?) \
                 ON CONFLICT(module_id, query_key, candidate) DO UPDATE SET \
                 use_count = use_count + excluded.use_count, \
                 last_seq = MAX(last_seq, excluded.last_seq)",
            )?;
            // Flush any previously queued transient-error entries first so usage counts and recency
            // order can never be inverted against this newer selection.
            for (d_mid, d_qk, d_cand, d_delta, d_seq) in &cache.dirty_generic_orders {
                let d_eff = (*d_seq).max(disk_max.saturating_add(1));
                disk_max = d_eff;
                ins.reset();
                ins.bind_text(1, d_mid)?;
                ins.bind_text(2, d_qk)?;
                ins.bind_text(3, d_cand)?;
                ins.bind_i64(4, (*d_delta).max(1) as i64)?;
                ins.bind_i64(5, d_eff)?;
                ins.step()?;
            }
            let effective_seq = seq.max(disk_max.saturating_add(1));
            ins.reset();
            ins.bind_text(1, module_id)?;
            ins.bind_text(2, query_key)?;
            ins.bind_text(3, candidate)?;
            ins.bind_i64(4, 1)?;
            ins.bind_i64(5, effective_seq)?;
            ins.step()?;
            let new_ver = bump_data_version_in_tx(&db)?;
            Ok((new_ver, effective_seq))
        })();
        match res {
            Ok((new_ver, effective_seq)) => {
                db.execute("COMMIT")?;
                Ok((prev_disk_ver, new_ver, effective_seq))
            }
            Err(e) => {
                let _ = db.execute("ROLLBACK");
                Err(e)
            }
        }
    })();

    match persist {
        Ok((prev_disk_ver, new_ver, effective_seq)) => {
            cache.dirty_generic_orders.clear();
            if prev_disk_ver != cache.data_version {
                if let Ok(fresh) = load_user_cache(path, 200) {
                    *cache = fresh;
                    return;
                }
            }
            cache.data_version = new_ver;
            cache.generic_next_seq = effective_seq.saturating_add(1);
        }
        Err(_) => {
            cache.dirty_generic_orders.push((
                module_id.to_string(),
                query_key.to_string(),
                candidate.to_string(),
                1,
                seq,
            ));
        }
    }
}

fn recompute_top_override_for_qstring(cache: &mut UserLearningCache, qstring: &str) {
    if let Some(entries) = cache.candidate_freqs.get(qstring) {
        if let Some((best_cand, _)) = entries
            .iter()
            .max_by(|(ca, &(cnt_a, seq_a)), (cb, &(cnt_b, seq_b))| {
                cnt_a
                    .cmp(&cnt_b)
                    .then_with(|| seq_a.cmp(&seq_b))
                    .then_with(|| cb.cmp(ca))
            })
        {
            cache
                .overrides
                .insert(qstring.to_string(), best_cand.clone());
            return;
        }
    }
}

/// Records a Cantonese candidate selection with durable usage-frequency counting (`use_count`,
/// `last_seq`) immediately in-memory and across processes via WAL `SmartMandarinUserData.db`.
pub fn record_cantonese_candidate_choice(
    path: &Path,
    qstring: &str,
    candidate: &str,
    cache: &mut UserLearningCache,
) {
    if qstring.is_empty() || candidate.is_empty() {
        return;
    }

    let seq = cache.freq_next_seq.max(1);
    cache.freq_next_seq = seq.saturating_add(1);

    {
        let entry = cache
            .candidate_freqs
            .entry(qstring.to_string())
            .or_default()
            .entry(candidate.to_string())
            .or_insert((0, 0));
        entry.0 = entry.0.saturating_add(1);
        entry.1 = seq;
    }
    recompute_top_override_for_qstring(cache, qstring);

    let persist = (|| -> Result<(i64, i64, i64), String> {
        let db = open_or_init_user_phrase_db(path, 200)?;
        db.execute("BEGIN IMMEDIATE")?;
        let prev_disk_ver = read_data_version(&db);
        let res = (|| -> Result<(i64, i64), String> {
            let mut max_st =
                db.prepare("SELECT COALESCE(MAX(last_seq), 0) FROM user_candidate_freq")?;
            let mut disk_max = if max_st.step()? == StepResult::Row {
                max_st.col_i64(0)
            } else {
                0
            };
            drop(max_st);

            let mut upsert = db.prepare(
                "INSERT INTO user_candidate_freq (qstring, candidate, use_count, last_seq) VALUES (?, ?, ?, ?) \
                 ON CONFLICT(qstring, candidate) DO UPDATE SET \
                 use_count = use_count + excluded.use_count, \
                 last_seq = MAX(last_seq, excluded.last_seq)",
            )?;

            let mut touched_qs: HashSet<String> = HashSet::new();
            for (d_q, d_cand, d_delta, d_seq) in &cache.dirty_candidate_freqs {
                let d_eff = (*d_seq).max(disk_max.saturating_add(1));
                disk_max = d_eff;
                upsert.reset();
                upsert.bind_text(1, d_q)?;
                upsert.bind_text(2, d_cand)?;
                upsert.bind_i64(3, (*d_delta).max(1))?;
                upsert.bind_i64(4, d_eff)?;
                upsert.step()?;
                touched_qs.insert(d_q.clone());
            }

            let effective_seq = seq.max(disk_max.saturating_add(1));
            upsert.reset();
            upsert.bind_text(1, qstring)?;
            upsert.bind_text(2, candidate)?;
            upsert.bind_i64(3, 1)?;
            upsert.bind_i64(4, effective_seq)?;
            upsert.step()?;
            drop(upsert);
            touched_qs.insert(qstring.to_string());

            // Keep `user_candidate_override_cache` synced to the highest-frequency candidate for each touched reading.
            sync_top_overrides_for_qstrings_in_tx(&db, &touched_qs)?;

            let new_ver = bump_data_version_in_tx(&db)?;
            Ok((new_ver, effective_seq))
        })();
        match res {
            Ok((new_ver, effective_seq)) => {
                db.execute("COMMIT")?;
                Ok((prev_disk_ver, new_ver, effective_seq))
            }
            Err(e) => {
                let _ = db.execute("ROLLBACK");
                Err(e)
            }
        }
    })();

    match persist {
        Ok((prev_disk_ver, new_ver, effective_seq)) => {
            cache.dirty_candidate_freqs.clear();
            if prev_disk_ver != cache.data_version {
                if let Ok(mut fresh) = load_user_cache(path, 200) {
                    // Retain unflushed bigrams/overrides/generic orders that this transaction did not write.
                    for (prev, cq, curr, prob) in std::mem::take(&mut cache.dirty_bigrams) {
                        fresh
                            .bigrams
                            .insert((prev.clone(), cq.clone(), curr.clone()), prob);
                        fresh.dirty_bigrams.push((prev, cq, curr, prob));
                    }
                    for (q, curr) in std::mem::take(&mut cache.dirty_overrides) {
                        if !fresh.candidate_freqs.contains_key(&q) {
                            fresh.overrides.insert(q.clone(), curr.clone());
                            fresh.dirty_overrides.push((q, curr));
                        }
                    }
                    for (mid, qk, cand, gdelta, gseq) in
                        std::mem::take(&mut cache.dirty_generic_orders)
                    {
                        bump_generic_order_in_memory(&mut fresh, &mid, &qk, &cand, gdelta, gseq);
                        fresh
                            .dirty_generic_orders
                            .push((mid, qk, cand, gdelta, gseq));
                    }
                    *cache = fresh;
                    return;
                }
            }
            cache.data_version = new_ver;
            cache.freq_next_seq = effective_seq.saturating_add(1);
        }
        Err(_) => {
            cache.dirty_candidate_freqs.push((
                qstring.to_string(),
                candidate.to_string(),
                1,
                seq,
            ));
        }
    }
}

fn sync_top_overrides_for_qstrings_in_tx(
    db: &SqliteDb,
    touched_qs: &HashSet<String>,
) -> Result<(), String> {
    if touched_qs.is_empty() {
        return Ok(());
    }
    let mut top_st = db.prepare(
        "SELECT candidate FROM user_candidate_freq WHERE qstring = ? ORDER BY use_count DESC, last_seq DESC LIMIT 1",
    )?;
    let mut del_ov =
        db.prepare("DELETE FROM user_candidate_override_cache WHERE qstring = ?")?;
    let mut ins_ov =
        db.prepare("INSERT INTO user_candidate_override_cache (qstring, current) VALUES (?, ?)")?;
    for tq in touched_qs {
        top_st.reset();
        top_st.bind_text(1, tq)?;
        if top_st.step()? == StepResult::Row {
            let top_cand = top_st.col_text(0);
            if !top_cand.is_empty() {
                del_ov.reset();
                del_ov.bind_text(1, tq)?;
                del_ov.step()?;
                ins_ov.reset();
                ins_ov.bind_text(1, tq)?;
                ins_ov.bind_text(2, &top_cand)?;
                ins_ov.step()?;
            }
        }
    }
    Ok(())
}

/// Epoch-aware flush (resolves `DEF-002`):
/// If another process (e.g. `KeyKeyPreferences.exe` importing a backup) bumped `data_version`,
/// discard stale pre-import dirty deltas while safely replaying additive `dirty_candidate_freqs`
/// deltas, then reload the merged state.
pub fn flush_or_reload_user_cache(path: &Path, cache: &mut UserLearningCache) -> Result<(), String> {
    if cache.dirty_bigrams.is_empty()
        && cache.dirty_overrides.is_empty()
        && cache.dirty_generic_orders.is_empty()
        && cache.dirty_candidate_freqs.is_empty()
    {
        return Ok(());
    }
    let db = open_or_init_user_phrase_db(path, 200)?;
    db.execute("BEGIN IMMEDIATE")?;

    let disk_ver = read_data_version(&db);
    if disk_ver != cache.data_version {
        if !cache.dirty_candidate_freqs.is_empty() || !cache.dirty_generic_orders.is_empty() {
            let replay = (|| -> Result<(), String> {
                if !cache.dirty_generic_orders.is_empty() {
                    let mut max_st = db.prepare(
                        "SELECT COALESCE(MAX(last_seq), 0) FROM generic_candidate_order",
                    )?;
                    let mut disk_max = if max_st.step()? == StepResult::Row {
                        max_st.col_i64(0)
                    } else {
                        0
                    };
                    drop(max_st);
                    let mut ins_go = db.prepare(
                        "INSERT INTO generic_candidate_order (module_id, query_key, candidate, use_count, last_seq) VALUES (?, ?, ?, ?, ?) \
                         ON CONFLICT(module_id, query_key, candidate) DO UPDATE SET \
                         use_count = use_count + excluded.use_count, \
                         last_seq = MAX(last_seq, excluded.last_seq)",
                    )?;
                    for (mid, qk, cand, delta, seq) in &cache.dirty_generic_orders {
                        let effective_seq = (*seq).max(disk_max.saturating_add(1));
                        disk_max = effective_seq;
                        ins_go.reset();
                        ins_go.bind_text(1, mid)?;
                        ins_go.bind_text(2, qk)?;
                        ins_go.bind_text(3, cand)?;
                        ins_go.bind_i64(4, (*delta).max(1) as i64)?;
                        ins_go.bind_i64(5, effective_seq)?;
                        ins_go.step()?;
                    }
                }
                if !cache.dirty_candidate_freqs.is_empty() {
                    let mut max_st =
                        db.prepare("SELECT COALESCE(MAX(last_seq), 0) FROM user_candidate_freq")?;
                    let mut disk_max = if max_st.step()? == StepResult::Row {
                        max_st.col_i64(0)
                    } else {
                        0
                    };
                    drop(max_st);
                    let mut upsert = db.prepare(
                        "INSERT INTO user_candidate_freq (qstring, candidate, use_count, last_seq) VALUES (?, ?, ?, ?) \
                         ON CONFLICT(qstring, candidate) DO UPDATE SET \
                         use_count = use_count + excluded.use_count, \
                         last_seq = MAX(last_seq, excluded.last_seq)",
                    )?;
                    let mut touched_qs: HashSet<String> = HashSet::new();
                    for (q, cand, delta, seq) in &cache.dirty_candidate_freqs {
                        let effective_seq = (*seq).max(disk_max.saturating_add(1));
                        disk_max = effective_seq;
                        upsert.reset();
                        upsert.bind_text(1, q)?;
                        upsert.bind_text(2, cand)?;
                        upsert.bind_i64(3, (*delta).max(1))?;
                        upsert.bind_i64(4, effective_seq)?;
                        upsert.step()?;
                        touched_qs.insert(q.clone());
                    }
                    drop(upsert);
                    sync_top_overrides_for_qstrings_in_tx(&db, &touched_qs)?;
                }
                bump_data_version_in_tx(&db)?;
                Ok(())
            })();
            match replay {
                Ok(()) => {
                    db.execute("COMMIT")?;
                    drop(db);
                    *cache = load_user_cache(path, 200)?;
                    return Ok(());
                }
                Err(e) => {
                    let _ = db.execute("ROLLBACK");
                    return Err(e);
                }
            }
        }
        let _ = db.execute("ROLLBACK");
        drop(db);
        *cache = load_user_cache(path, 200)?;
        return Ok(());
    }

    let apply = (|| -> Result<i64, String> {
        {
            let mut del_bi = db.prepare(
                "DELETE FROM user_bigram_cache WHERE qstring = ? AND previous = ? AND current = ?",
            )?;
            let mut ins_bi = db.prepare(
                "INSERT INTO user_bigram_cache (qstring, previous, current, probability) VALUES (?, ?, ?, ?)",
            )?;
            for (prev, cq, curr, prob) in &cache.dirty_bigrams {
                del_bi.reset();
                del_bi.bind_text(1, cq)?;
                del_bi.bind_text(2, prev)?;
                del_bi.bind_text(3, curr)?;
                del_bi.step()?;

                ins_bi.reset();
                ins_bi.bind_text(1, cq)?;
                ins_bi.bind_text(2, prev)?;
                ins_bi.bind_text(3, curr)?;
                ins_bi.bind_f64(4, *prob as f64)?;
                ins_bi.step()?;
            }
        }
        {
            let mut del_ov =
                db.prepare("DELETE FROM user_candidate_override_cache WHERE qstring = ?")?;
            let mut ins_ov = db.prepare(
                "INSERT INTO user_candidate_override_cache (qstring, current) VALUES (?, ?)",
            )?;
            for (q, curr) in &cache.dirty_overrides {
                del_ov.reset();
                del_ov.bind_text(1, q)?;
                del_ov.step()?;

                ins_ov.reset();
                ins_ov.bind_text(1, q)?;
                ins_ov.bind_text(2, curr)?;
                ins_ov.step()?;
            }
        }
        if !cache.dirty_generic_orders.is_empty() {
            let mut max_st =
                db.prepare("SELECT COALESCE(MAX(last_seq), 0) FROM generic_candidate_order")?;
            let mut disk_max = if max_st.step()? == StepResult::Row {
                max_st.col_i64(0)
            } else {
                0
            };
            drop(max_st);
            let mut ins_go = db.prepare(
                "INSERT INTO generic_candidate_order (module_id, query_key, candidate, use_count, last_seq) VALUES (?, ?, ?, ?, ?) \
                 ON CONFLICT(module_id, query_key, candidate) DO UPDATE SET \
                 use_count = use_count + excluded.use_count, \
                 last_seq = MAX(last_seq, excluded.last_seq)",
            )?;
            for (mid, qk, cand, delta, seq) in &cache.dirty_generic_orders {
                let effective_seq = (*seq).max(disk_max.saturating_add(1));
                disk_max = effective_seq;
                ins_go.reset();
                ins_go.bind_text(1, mid)?;
                ins_go.bind_text(2, qk)?;
                ins_go.bind_text(3, cand)?;
                ins_go.bind_i64(4, (*delta).max(1) as i64)?;
                ins_go.bind_i64(5, effective_seq)?;
                ins_go.step()?;
            }
        }
        if !cache.dirty_candidate_freqs.is_empty() {
            let mut max_st =
                db.prepare("SELECT COALESCE(MAX(last_seq), 0) FROM user_candidate_freq")?;
            let mut disk_max = if max_st.step()? == StepResult::Row {
                max_st.col_i64(0)
            } else {
                0
            };
            drop(max_st);
            let mut upsert = db.prepare(
                "INSERT INTO user_candidate_freq (qstring, candidate, use_count, last_seq) VALUES (?, ?, ?, ?) \
                 ON CONFLICT(qstring, candidate) DO UPDATE SET \
                 use_count = use_count + excluded.use_count, \
                 last_seq = MAX(last_seq, excluded.last_seq)",
            )?;
            let mut touched_qs: HashSet<String> = HashSet::new();
            for (q, cand, delta, seq) in &cache.dirty_candidate_freqs {
                let effective_seq = (*seq).max(disk_max.saturating_add(1));
                disk_max = effective_seq;
                upsert.reset();
                upsert.bind_text(1, q)?;
                upsert.bind_text(2, cand)?;
                upsert.bind_i64(3, (*delta).max(1))?;
                upsert.bind_i64(4, effective_seq)?;
                upsert.step()?;
                touched_qs.insert(q.clone());
            }
            drop(upsert);
            sync_top_overrides_for_qstrings_in_tx(&db, &touched_qs)?;
        }
        bump_data_version_in_tx(&db)
    })();

    match apply {
        Ok(new_ver) => {
            db.execute("COMMIT")?;
            cache.data_version = new_ver;
            cache.dirty_bigrams.clear();
            cache.dirty_overrides.clear();
            cache.dirty_generic_orders.clear();
            cache.dirty_candidate_freqs.clear();
            Ok(())
        }
        Err(e) => {
            let _ = db.execute("ROLLBACK");
            Err(e)
        }
    }
}

pub fn check_and_reload_user_cache_if_stale(path: &Path, cache: &mut UserLearningCache) -> bool {
    if !path.is_file() {
        return false;
    }
    let Some(path_str) = path.to_str() else {
        return false;
    };
    let Ok(db) = SqliteDb::open_readonly(path_str) else {
        return false;
    };
    db.busy_timeout(200);
    let disk_ver = read_data_version(&db);
    if disk_ver == cache.data_version {
        return false;
    }
    drop(db);
    if let Ok(fresh) = load_user_cache(path, 200) {
        *cache = fresh;
        return true;
    }
    false
}

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum InlinePhraseSaveResult {
    Added,
    AlreadyExists,
    DbError,
}

/// Inserts a user phrase directly from SmartMandarin / SmartCantonese inline quick-save
/// (`Ctrl+2..6`) or mark-mode (`Shift+Arrow` + `Enter`), distinguishing duplicates from DB failures.
pub fn add_user_unigram_inline(
    path: &Path,
    qstring: &str,
    phrase: &str,
    cache: &mut UserLearningCache,
) -> InlinePhraseSaveResult {
    if qstring.is_empty() || phrase.is_empty() {
        return InlinePhraseSaveResult::DbError;
    }
    let Ok(db) = open_or_init_user_phrase_db(path, 200) else {
        return InlinePhraseSaveResult::DbError;
    };
    if db.execute("BEGIN IMMEDIATE").is_err() {
        return InlinePhraseSaveResult::DbError;
    }
    let prev_disk_ver = read_data_version(&db);
    enum TxErr {
        Exists,
        Sql,
    }
    let res = (|| -> Result<i64, TxErr> {
        let mut chk = db
            .prepare("SELECT 1 FROM user_unigrams WHERE qstring = ? AND current = ? LIMIT 1")
            .map_err(|_| TxErr::Sql)?;
        chk.bind_text(1, qstring).map_err(|_| TxErr::Sql)?;
        chk.bind_text(2, phrase).map_err(|_| TxErr::Sql)?;
        if chk.step().map_err(|_| TxErr::Sql)? == StepResult::Row {
            return Err(TxErr::Exists);
        }
        let mut ins = db
            .prepare(
                "INSERT INTO user_unigrams (qstring, current, probability, backoff) VALUES (?, ?, -0.001, 0.0)",
            )
            .map_err(|_| TxErr::Sql)?;
        ins.bind_text(1, qstring).map_err(|_| TxErr::Sql)?;
        ins.bind_text(2, phrase).map_err(|_| TxErr::Sql)?;
        ins.step().map_err(|_| TxErr::Sql)?;
        let mut unex = db
            .prepare("DELETE FROM user_phrase_exclusions WHERE qstring = ? AND current = ?")
            .map_err(|_| TxErr::Sql)?;
        unex.bind_text(1, qstring).map_err(|_| TxErr::Sql)?;
        unex.bind_text(2, phrase).map_err(|_| TxErr::Sql)?;
        unex.step().map_err(|_| TxErr::Sql)?;
        bump_data_version_in_tx(&db).map_err(|_| TxErr::Sql)
    })();
    match res {
        Ok(new_ver) => {
            if db.execute("COMMIT").is_ok() {
                drop(db);
                if prev_disk_ver != cache.data_version {
                    if let Ok(fresh) = load_user_cache(path, 200) {
                        *cache = fresh;
                        return InlinePhraseSaveResult::Added;
                    }
                }
                cache.data_version = new_ver;
                cache
                    .exclusions
                    .remove(&(qstring.to_string(), phrase.to_string()));
                cache
                    .unigrams
                    .entry(qstring.to_string())
                    .or_default()
                    .push((phrase.to_string(), -0.001, 0.0));
                return InlinePhraseSaveResult::Added;
            }
            let _ = db.execute("ROLLBACK");
            InlinePhraseSaveResult::DbError
        }
        Err(TxErr::Exists) => {
            let _ = db.execute("ROLLBACK");
            if prev_disk_ver != cache.data_version {
                drop(db);
                if let Ok(fresh) = load_user_cache(path, 200) {
                    *cache = fresh;
                }
            }
            InlinePhraseSaveResult::AlreadyExists
        }
        Err(TxErr::Sql) => {
            let _ = db.execute("ROLLBACK");
            InlinePhraseSaveResult::DbError
        }
    }
}

/// Forgets learned state for `(qstring, phrase)` (removing user unigrams, candidate overrides,
/// and learned bigrams) and optionally inserts `(qstring, phrase)` into `user_phrase_exclusions`
/// when `exclude_system` is true so system lexicon candidates stop surfacing.
pub fn forget_or_exclude_smart_candidate(
    path: &Path,
    qstring: &str,
    phrase: &str,
    exclude_system: bool,
    cache: &mut UserLearningCache,
) -> bool {
    if qstring.is_empty() || phrase.is_empty() {
        return false;
    }

    // Update in-memory cache immediately.
    if let Some(list) = cache.unigrams.get_mut(qstring) {
        list.retain(|(cur, _, _)| cur != phrase);
        if list.is_empty() {
            cache.unigrams.remove(qstring);
        }
    }
    if cache
        .overrides
        .get(qstring)
        .map(|s| s == phrase)
        .unwrap_or(false)
    {
        cache.overrides.remove(qstring);
    }
    cache
        .dirty_overrides
        .retain(|(q, cur)| !(q == qstring && cur == phrase));
    cache
        .bigrams
        .retain(|(_, cq, cur), _| !(cq == qstring && cur == phrase));
    cache
        .dirty_bigrams
        .retain(|(_, cq, cur, _)| !(cq == qstring && cur == phrase));
    let base_freq_q: Option<String> = qstring
        .strip_prefix("@CT:")
        .and_then(|rest| rest.strip_suffix(|c: char| c.is_ascii_digit()))
        .filter(|b| !b.is_empty())
        .map(|b| format!("@C:{b}"));
    for fq in std::iter::once(qstring).chain(base_freq_q.as_deref()) {
        if let Some(m) = cache.candidate_freqs.get_mut(fq) {
            m.remove(phrase);
            if m.is_empty() {
                cache.candidate_freqs.remove(fq);
            }
        }
        cache
            .dirty_candidate_freqs
            .retain(|(q, cur, _, _)| !(q == fq && cur == phrase));
        if cache.overrides.get(fq).map(|s| s == phrase).unwrap_or(false) {
            cache.overrides.remove(fq);
            recompute_top_override_for_qstring(cache, fq);
        }
    }
    if exclude_system {
        cache
            .exclusions
            .insert((qstring.to_string(), phrase.to_string()));
    }

    let Ok(db) = open_or_init_user_phrase_db(path, 200) else {
        return false;
    };
    if db.execute("BEGIN IMMEDIATE").is_err() {
        return false;
    }
    let prev_disk_ver = read_data_version(&db);
    let res = (|| -> Result<i64, String> {
        {
            let mut st =
                db.prepare("DELETE FROM user_unigrams WHERE qstring = ? AND current = ?")?;
            st.bind_text(1, qstring)?;
            st.bind_text(2, phrase)?;
            st.step()?;
        }
        {
            let mut st = db.prepare(
                "DELETE FROM user_candidate_override_cache WHERE qstring = ? AND current = ?",
            )?;
            st.bind_text(1, qstring)?;
            st.bind_text(2, phrase)?;
            st.step()?;
        }
        {
            let mut st = db.prepare(
                "DELETE FROM user_candidate_freq WHERE qstring = ? AND candidate = ?",
            )?;
            for fq in std::iter::once(qstring).chain(base_freq_q.as_deref()) {
                st.reset();
                st.bind_text(1, fq)?;
                st.bind_text(2, phrase)?;
                st.step()?;
            }
        }
        if let Some(ref bq) = base_freq_q {
            let mut st = db.prepare(
                "DELETE FROM user_candidate_override_cache WHERE qstring = ? AND current = ?",
            )?;
            st.bind_text(1, bq)?;
            st.bind_text(2, phrase)?;
            st.step()?;
        }
        {
            let mut touched_qs: HashSet<String> = HashSet::new();
            touched_qs.insert(qstring.to_string());
            if let Some(ref bq) = base_freq_q {
                touched_qs.insert(bq.clone());
            }
            sync_top_overrides_for_qstrings_in_tx(&db, &touched_qs)?;
        }
        {
            // Exact literal suffix check (never LIKE, which treats '_' in 79x79 Bopomofo keys as wildcard).
            let mut st = db.prepare(
                "DELETE FROM user_bigram_cache WHERE current = ? AND (qstring = ? OR (length(qstring) > length(?) AND substr(qstring, length(qstring) - length(?)) = ' ' || ?))",
            )?;
            st.bind_text(1, phrase)?;
            st.bind_text(2, qstring)?;
            st.bind_text(3, qstring)?;
            st.bind_text(4, qstring)?;
            st.bind_text(5, qstring)?;
            st.step()?;
        }
        if exclude_system {
            let mut ins = db.prepare(
                "INSERT OR REPLACE INTO user_phrase_exclusions (qstring, current) VALUES (?, ?)",
            )?;
            ins.bind_text(1, qstring)?;
            ins.bind_text(2, phrase)?;
            ins.step()?;
        }
        bump_data_version_in_tx(&db)
    })();

    match res {
        Ok(new_ver) if db.execute("COMMIT").is_ok() => {
            drop(db);
            if prev_disk_ver != cache.data_version {
                if let Ok(fresh) = load_user_cache(path, 200) {
                    *cache = fresh;
                    return true;
                }
            }
            cache.data_version = new_ver;
            true
        }
        _ => {
            let _ = db.execute("ROLLBACK");
            false
        }
    }
}

/// Removes a single Generic `.cin` MRU ordering entry so accidental promotion can be reset inline.
pub fn remove_generic_candidate_order(
    path: &Path,
    module_id: &str,
    query_key: &str,
    candidate: &str,
    cache: &mut UserLearningCache,
) -> bool {
    if module_id.is_empty() || query_key.is_empty() || candidate.is_empty() {
        return false;
    }

    let key = (module_id.to_string(), query_key.to_string());
    if let Some(list) = cache.generic_orders.get_mut(&key) {
        list.retain(|x| x.candidate != candidate);
        if list.is_empty() {
            cache.generic_orders.remove(&key);
        }
    }
    cache
        .dirty_generic_orders
        .retain(|(m, q, c, _, _)| !(m == module_id && q == query_key && c == candidate));

    let Ok(db) = open_or_init_user_phrase_db(path, 200) else {
        return false;
    };
    if db.execute("BEGIN IMMEDIATE").is_err() {
        return false;
    }
    let prev_disk_ver = read_data_version(&db);
    let res = (|| -> Result<i64, String> {
        let mut del = db.prepare(
            "DELETE FROM generic_candidate_order WHERE module_id = ? AND query_key = ? AND candidate = ?",
        )?;
        del.bind_text(1, module_id)?;
        del.bind_text(2, query_key)?;
        del.bind_text(3, candidate)?;
        del.step()?;
        bump_data_version_in_tx(&db)
    })();

    match res {
        Ok(new_ver) if db.execute("COMMIT").is_ok() => {
            drop(db);
            if prev_disk_ver != cache.data_version {
                if let Ok(fresh) = load_user_cache(path, 200) {
                    *cache = fresh;
                    return true;
                }
            }
            cache.data_version = new_ver;
            true
        }
        _ => {
            let _ = db.execute("ROLLBACK");
            false
        }
    }
}

// ---------------------------------------------------------------------------
// PhraseBridge C-ABI backing functions (used by KeyKeyPhraseHelper.dll & tests)
// ---------------------------------------------------------------------------

pub fn phrase_get_count(user_db_path: &Path) -> i32 {
    let Ok(db) = open_or_init_user_phrase_db(user_db_path, 1000) else {
        return -1;
    };
    let Ok(mut st) = db.prepare("SELECT COUNT(*) FROM user_unigrams") else {
        return -1;
    };
    match st.step() {
        Ok(StepResult::Row) => st.col_i64(0) as i32,
        _ => -1,
    }
}

pub fn phrase_get_row(user_db_path: &Path, row_index: i32) -> Option<(String, String)> {
    if row_index < 0 {
        return None;
    }
    let db = open_or_init_user_phrase_db(user_db_path, 1000).ok()?;
    let mut st = db
        .prepare("SELECT qstring, current FROM user_unigrams ORDER BY rowid ASC LIMIT 1 OFFSET ?")
        .ok()?;
    st.bind_i64(1, row_index as i64).ok()?;
    if st.step().ok()? == StepResult::Row {
        let qs = st.col_text(0);
        let cur = st.col_text(1);
        let reading = qstring_to_user_reading(&qs);
        return Some((cur, reading));
    }
    None
}

fn open_system_lexicon_for_readings(system_path: &Path) -> Option<Arc<LexiconStore>> {
    let is_klm = system_path
        .extension()
        .and_then(|e| e.to_str())
        .map(|e| e.eq_ignore_ascii_case("klm"))
        .unwrap_or(false);
    if is_klm && system_path.is_file() {
        if let Ok(store) = LexiconStore::open_mmap_lightweight(system_path) {
            return Some(Arc::new(store));
        }
    }
    let sibling_klm = system_path.with_file_name("KeyKeyLexicon.klm");
    if sibling_klm.is_file() {
        if let Ok(store) = LexiconStore::open_mmap_lightweight(&sibling_klm) {
            return Some(Arc::new(store));
        }
    }
    if system_path.is_file() && !is_klm {
        if let Ok(store) = LexiconStore::load_from_sqlite_readonly(system_path) {
            return Some(Arc::new(store));
        }
    }
    None
}

pub fn phrase_get_readings_for_char(system_db_path: &Path, single_char: &str) -> Vec<String> {
    if single_char.is_empty() {
        return Vec::new();
    }
    let Some(store) = open_system_lexicon_for_readings(system_db_path) else {
        return Vec::new();
    };

    // `@CANNED:<locale>` returns built-in symbol categories in a SINGLE Vec element delimited
    // internally by `\x1E` (category) and `\x1F` (name, is_button_list, items...) so `ffi.rs`'s
    // `list.join("|")` never splits literal `|` symbols inside built-in symbol lists.
    if let Some(locale_raw) = single_char.strip_prefix("@CANNED:") {
        let locale = if locale_raw.trim().is_empty() {
            "zh_HK"
        } else {
            locale_raw.trim()
        };
        let sys_cats = crate::engine::parse_canned_categories_from_xml_for_locale(
            &store.canned_messages_xml,
            locale,
        );
        let has_common = sys_cats.iter().any(|c| {
            c.name == "常用符號"
                || c.name == "常用符号"
                || c.name.eq_ignore_ascii_case("Common")
        });
        let mut cats = Vec::with_capacity(sys_cats.len() + 1);
        if !has_common {
            cats.push(crate::engine::builtin_common_punctuation_category(locale));
        }
        cats.extend(sys_cats);
        let clean = |s: &str| s.replace(['\x1E', '\x1F'], "");
        let mut encoded = String::new();
        for (i, cat) in cats.iter().enumerate() {
            if i > 0 {
                encoded.push('\x1E');
            }
            encoded.push_str(&clean(&cat.name));
            encoded.push('\x1F');
            encoded.push(if cat.is_button_list { '1' } else { '0' });
            for item in &cat.items {
                encoded.push('\x1F');
                encoded.push_str(&clean(item));
            }
        }
        return if encoded.is_empty() {
            Vec::new()
        } else {
            vec![encoded]
        };
    }

    // `@CANTO_SCHEME:<scheme>:<char>` returns toneless Cantonese syllables formatted in the user's
    // active romanization scheme (`Yale`, `Jyutping`, `SidneyLau`, `EduHK`) for the Phrase Editor.
    if let Some(rest) = single_char.strip_prefix("@CANTO_SCHEME:") {
        if let Some((scheme_name, target_char)) = rest.split_once(':') {
            if target_char.is_empty() {
                return Vec::new();
            }
            let scheme = crate::cantonese::CantoneseScheme::from_name(scheme_name);
            let mut out = Vec::new();
            for tok in lookup_cantonese_readings(&store, target_char) {
                let syl = crate::cantonese::jyutping_toned_to_scheme(scheme, tok, false);
                if !syl.is_empty() && !out.contains(&syl) {
                    out.push(syl);
                }
            }
            return out;
        }
    }

    let (prefer_cantonese, target_char) = match single_char.strip_prefix("@CANTO:") {
        Some(rest) => (true, rest),
        None => (false, single_char),
    };
    if target_char.is_empty() {
        return Vec::new();
    }

    let collect_bpmf = || {
        let mut bpmf = Vec::new();
        for key in store.find_bpmf_keys_for_char(target_char) {
            if is_single_syllable_key(&key) {
                let composed = BopomofoSyllable::from_absolute_order_string(&key).composed_string();
                if !composed.is_empty() && !bpmf.contains(&composed) {
                    bpmf.push(composed);
                }
            }
        }
        bpmf
    };

    let collect_canto = || {
        let mut canto = Vec::new();
        for tok in lookup_cantonese_readings(&store, target_char) {
            if let Some((base, _)) = split_jyutping_syllable(tok) {
                let label = format!("粵:{base}");
                if !canto.contains(&label) {
                    canto.push(label);
                }
            }
        }
        canto
    };

    if prefer_cantonese {
        let canto = collect_canto();
        if !canto.is_empty() {
            return canto;
        }
        return collect_bpmf();
    }

    let bpmf = collect_bpmf();
    if !bpmf.is_empty() {
        return bpmf;
    }
    collect_canto()
}

pub fn phrase_add_or_update(user_db_path: &Path, phrase: &str, bpmf_reading: &str) -> bool {
    let phrase_chars = phrase.chars().count();
    if phrase_chars == 0 || bpmf_reading.is_empty() {
        return false;
    }
    let Some(qstring) = parse_validated_user_reading_qstring(bpmf_reading, phrase_chars, true) else {
        return false;
    };
    let Ok(db) = open_or_init_user_phrase_db(user_db_path, 1000) else {
        return false;
    };
    if db.execute("BEGIN IMMEDIATE").is_err() {
        return false;
    }
    let ok = (|| -> Result<(), String> {
        {
            let mut del =
                db.prepare("DELETE FROM user_unigrams WHERE qstring = ? AND current = ?")?;
            del.bind_text(1, &qstring)?;
            del.bind_text(2, phrase)?;
            del.step()?;
        }
        {
            let mut ins = db.prepare(
                "INSERT INTO user_unigrams (qstring, current, probability, backoff) VALUES (?, ?, -0.001, 0.0)",
            )?;
            ins.bind_text(1, &qstring)?;
            ins.bind_text(2, phrase)?;
            ins.step()?;
        }
        {
            let mut unex = db.prepare(
                "DELETE FROM user_phrase_exclusions WHERE qstring = ? AND current = ?",
            )?;
            unex.bind_text(1, &qstring)?;
            unex.bind_text(2, phrase)?;
            unex.step()?;
        }
        bump_data_version_in_tx(&db)?;
        Ok(())
    })();
    if ok.is_ok() && db.execute("COMMIT").is_ok() {
        true
    } else {
        let _ = db.execute("ROLLBACK");
        false
    }
}

pub fn phrase_delete_row(user_db_path: &Path, row_index: i32) -> bool {
    if row_index < 0 {
        return false;
    }
    let Ok(db) = open_or_init_user_phrase_db(user_db_path, 1000) else {
        return false;
    };
    if db.execute("BEGIN IMMEDIATE").is_err() {
        return false;
    }
    let deleted = (|| -> Result<bool, String> {
        let rowid = {
            let mut sel =
                db.prepare("SELECT rowid FROM user_unigrams ORDER BY rowid ASC LIMIT 1 OFFSET ?")?;
            sel.bind_i64(1, row_index as i64)?;
            if sel.step()? != StepResult::Row {
                return Ok(false);
            }
            sel.col_i64(0)
        };
        let mut del = db.prepare("DELETE FROM user_unigrams WHERE rowid = ?")?;
        del.bind_i64(1, rowid)?;
        del.step()?;
        let changed = db.changes() > 0;
        if changed {
            bump_data_version_in_tx(&db)?;
        }
        Ok(changed)
    })();
    match deleted {
        Ok(true) if db.execute("COMMIT").is_ok() => true,
        _ => {
            let _ = db.execute("ROLLBACK");
            false
        }
    }
}

pub fn phrase_delete_exact(user_db_path: &Path, phrase: &str, bpmf_reading: &str) -> bool {
    if phrase.is_empty() || bpmf_reading.is_empty() {
        return false;
    }
    let Some(qstring) = parse_validated_user_reading_qstring(bpmf_reading, 0, false) else {
        return false;
    };
    let Ok(db) = open_or_init_user_phrase_db(user_db_path, 1000) else {
        return false;
    };
    if db.execute("BEGIN IMMEDIATE").is_err() {
        return false;
    }
    let res = (|| -> Result<bool, String> {
        let mut del = db.prepare("DELETE FROM user_unigrams WHERE qstring = ? AND current = ?")?;
        del.bind_text(1, &qstring)?;
        del.bind_text(2, phrase)?;
        del.step()?;
        let changed = db.changes() > 0;
        if changed {
            bump_data_version_in_tx(&db)?;
        }
        Ok(changed)
    })();
    match res {
        Ok(true) if db.execute("COMMIT").is_ok() => true,
        _ => {
            let _ = db.execute("ROLLBACK");
            false
        }
    }
}

pub fn phrase_get_exclusion_count(user_db_path: &Path) -> i32 {
    let Ok(db) = open_or_init_user_phrase_db(user_db_path, 1000) else {
        return -1;
    };
    let Ok(mut st) = db.prepare("SELECT COUNT(*) FROM user_phrase_exclusions") else {
        return -1;
    };
    match st.step() {
        Ok(StepResult::Row) => st.col_i64(0) as i32,
        _ => -1,
    }
}

pub fn phrase_get_exclusion_row(user_db_path: &Path, row_index: i32) -> Option<(String, String)> {
    if row_index < 0 {
        return None;
    }
    let db = open_or_init_user_phrase_db(user_db_path, 1000).ok()?;
    let mut st = db
        .prepare(
            "SELECT qstring, current FROM user_phrase_exclusions ORDER BY current ASC, qstring ASC LIMIT 1 OFFSET ?",
        )
        .ok()?;
    st.bind_i64(1, row_index as i64).ok()?;
    if st.step().ok()? == StepResult::Row {
        let qs = st.col_text(0);
        let cur = st.col_text(1);
        let reading = qstring_to_user_reading(&qs);
        return Some((cur, reading));
    }
    None
}

pub fn phrase_add_exclusion(user_db_path: &Path, phrase: &str, bpmf_reading: &str) -> bool {
    if phrase.is_empty() || bpmf_reading.is_empty() {
        return false;
    }
    let expected = phrase.chars().count();
    let Some(qstring) = parse_validated_user_reading_qstring(bpmf_reading, expected, true) else {
        return false;
    };
    let Ok(db) = open_or_init_user_phrase_db(user_db_path, 1000) else {
        return false;
    };
    if db.execute("BEGIN IMMEDIATE").is_err() {
        return false;
    }
    let res = (|| -> Result<(), String> {
        let mut ins = db.prepare(
            "INSERT OR REPLACE INTO user_phrase_exclusions (qstring, current) VALUES (?, ?)",
        )?;
        ins.bind_text(1, &qstring)?;
        ins.bind_text(2, phrase)?;
        ins.step()?;
        bump_data_version_in_tx(&db)?;
        Ok(())
    })();
    if res.is_ok() && db.execute("COMMIT").is_ok() {
        true
    } else {
        let _ = db.execute("ROLLBACK");
        false
    }
}

pub fn phrase_remove_exclusion(user_db_path: &Path, phrase: &str, bpmf_reading: &str) -> bool {
    if phrase.is_empty() || bpmf_reading.is_empty() {
        return false;
    }
    let Some(qstring) = parse_validated_user_reading_qstring(bpmf_reading, 0, false) else {
        return false;
    };
    let Ok(db) = open_or_init_user_phrase_db(user_db_path, 1000) else {
        return false;
    };
    if db.execute("BEGIN IMMEDIATE").is_err() {
        return false;
    }
    let res = (|| -> Result<bool, String> {
        let mut del =
            db.prepare("DELETE FROM user_phrase_exclusions WHERE qstring = ? AND current = ?")?;
        del.bind_text(1, &qstring)?;
        del.bind_text(2, phrase)?;
        del.step()?;
        let changed = db.changes() > 0;
        if changed {
            bump_data_version_in_tx(&db)?;
        }
        Ok(changed)
    })();
    match res {
        Ok(true) if db.execute("COMMIT").is_ok() => true,
        _ => {
            let _ = db.execute("ROLLBACK");
            false
        }
    }
}

pub fn phrase_export_file(user_db_path: &Path, file_path: &Path) -> bool {
    if file_path.as_os_str().is_empty() || file_path.is_dir() {
        return false;
    }
    let Ok(db) = open_or_init_user_phrase_db(user_db_path, 1000) else {
        return false;
    };
    let mut out = String::from("MJSR version 1.0.0\n");
    {
        let Ok(mut st) =
            db.prepare("SELECT qstring, current, probability, backoff FROM user_unigrams ORDER BY rowid ASC")
        else {
            return false;
        };
        while let Ok(StepResult::Row) = st.step() {
            let qs = st.col_text(0);
            let cur = st.col_text(1);
            let prob = st.col_f64(2);
            let back = st.col_f64(3);
            let reading = qstring_to_user_reading(&qs);
            if !cur.is_empty() && !reading.is_empty() {
                out.push_str(&format!("{cur}\t{reading}\t{prob}\t{back}\n"));
            }
        }
    }

    // Snapshot user_bigram_cache and user_candidate_override_cache into a clean temp SQLite DB
    // hex-encoded inside <database>...</database> (compatible with MJSR version 1.0.0 backups).
    let seq = IMPORT_TMP_SEQ.fetch_add(1, Ordering::Relaxed);
    let tmp_db_path = std::env::temp_dir().join(format!(
        "keykey_export_{}_{}.db",
        std::process::id(),
        seq
    ));
    let _ = fs::remove_file(&tmp_db_path);
    let hex_ok = (|| -> Result<String, String> {
        {
            let exp_db = SqliteDb::open_readwrite_create(
                tmp_db_path.to_str().ok_or("bad temp path")?,
            )?;
            exp_db.execute(
                "CREATE TABLE user_bigram_cache (qstring TEXT, previous TEXT, current TEXT, probability REAL);",
            )?;
            exp_db.execute(
                "CREATE TABLE user_candidate_override_cache (qstring TEXT, current TEXT);",
            )?;
            exp_db.execute("BEGIN")?;
            {
                let mut src = db.prepare(
                    "SELECT qstring, previous, current, probability FROM user_bigram_cache",
                )?;
                let mut dst = exp_db.prepare(
                    "INSERT INTO user_bigram_cache VALUES (?, ?, ?, ?)",
                )?;
                while src.step()? == StepResult::Row {
                    dst.reset();
                    dst.bind_text(1, &src.col_text(0))?;
                    dst.bind_text(2, &src.col_text(1))?;
                    dst.bind_text(3, &src.col_text(2))?;
                    dst.bind_f64(4, src.col_f64(3))?;
                    dst.step()?;
                }
            }
            {
                let mut src =
                    db.prepare("SELECT qstring, current FROM user_candidate_override_cache")?;
                let mut dst =
                    exp_db.prepare("INSERT INTO user_candidate_override_cache VALUES (?, ?)")?;
                while src.step()? == StepResult::Row {
                    dst.reset();
                    dst.bind_text(1, &src.col_text(0))?;
                    dst.bind_text(2, &src.col_text(1))?;
                    dst.step()?;
                }
            }
            exp_db.execute("COMMIT")?;
        }
        let raw = fs::read(&tmp_db_path).map_err(|e| format!("{e}"))?;
        let mut hex = String::with_capacity(raw.len() * 2);
        const HEX: &[u8; 16] = b"0123456789abcdef";
        for b in raw {
            hex.push(HEX[(b >> 4) as usize] as char);
            hex.push(HEX[(b & 0x0f) as usize] as char);
        }
        Ok(hex)
    })();
    let _ = fs::remove_file(&tmp_db_path);

    if let Ok(hex) = hex_ok {
        out.push_str("<database>\n");
        out.push_str(&hex);
        out.push_str("\n</database>\n");
    }

    fs::write(file_path, out.as_bytes()).is_ok()
}

fn decode_hex_bytes(hex: &str) -> Option<Vec<u8>> {
    let clean: Vec<u8> = hex.bytes().filter(|b| !b.is_ascii_whitespace()).collect();
    if clean.is_empty() || clean.len() % 2 != 0 {
        return None;
    }
    let mut out = Vec::with_capacity(clean.len() / 2);
    for pair in clean.chunks_exact(2) {
        let hi = hex_nibble(pair[0])?;
        let lo = hex_nibble(pair[1])?;
        out.push((hi << 4) | lo);
    }
    Some(out)
}

fn hex_nibble(b: u8) -> Option<u8> {
    match b {
        b'0'..=b'9' => Some(b - b'0'),
        b'a'..=b'f' => Some(b - b'a' + 10),
        b'A'..=b'F' => Some(b - b'A' + 10),
        _ => None,
    }
}

/// Attempts to parse a single non-`MJSR` user phrase line from McBopomofo / vChewing `data.txt`
/// (`詞彙 ㄅ-ㄆ-ㄇ`, `詞彙 ㄅ ㄆ ㄇ`, optional trailing weight) or UTF-8 TSV (`詞彙\tㄅ,ㄆ,ㄇ` or reversed).
fn parse_universal_phrase_line(line: &str) -> Option<(String, String, f64, f64)> {
    let trimmed = line.trim_start_matches('\u{FEFF}').trim();
    if trimmed.is_empty()
        || trimmed.starts_with('#')
        || trimmed.starts_with(';')
        || trimmed.starts_with("//")
    {
        return None;
    }

    let try_pair = |phrase: &str, raw_reading: &str, prob: f64, back: f64| -> Option<(String, String, f64, f64)> {
        let p = phrase.trim();
        let r = raw_reading.trim();
        if p.is_empty() || r.is_empty() {
            return None;
        }
        // Reject pure Bopomofo or ASCII-only strings as the target phrase when matching reversed order.
        if p.chars().all(|c| c.is_ascii()) {
            return None;
        }
        let normalized = r.replace('-', ",");
        let qs = parse_validated_user_reading_qstring(&normalized, p.chars().count(), true)?;
        Some((qs, p.to_string(), prob, back))
    };

    // 1. Tab-separated (supports `phrase \t reading [\t prob [\t back]]` and `reading \t phrase`)
    if trimmed.contains('\t') {
        let cols: Vec<&str> = trimmed.split('\t').map(|s| s.trim()).collect();
        if cols.len() >= 2 {
            let prob = cols
                .get(2)
                .and_then(|s| s.parse::<f64>().ok())
                .filter(|v| v.is_finite() && *v <= 0.0 && *v >= -15.0)
                .unwrap_or(-0.001);
            let back = cols
                .get(3)
                .and_then(|s| s.parse::<f64>().ok())
                .filter(|v| v.is_finite())
                .unwrap_or(0.0);
            if let Some(hit) = try_pair(cols[0], cols[1], prob, back) {
                return Some(hit);
            }
            if let Some(hit) = try_pair(cols[1], cols[0], prob, back) {
                return Some(hit);
            }
        }
    }

    // 2. Whitespace-separated (`詞 ㄅ-ㄆ-ㄇ`, `詞 ㄅ ㄆ ㄇ`, optional trailing numeric score)
    let cols: Vec<&str> = trimmed.split_whitespace().collect();
    if cols.len() < 2 {
        return None;
    }
    if cols.len() == 2 {
        if let Some(hit) = try_pair(cols[0], cols[1], -0.001, 0.0) {
            return Some(hit);
        }
        return try_pair(cols[1], cols[0], -0.001, 0.0);
    }

    // cols.len() >= 3:
    // Case A: `phrase reading-with-hyphen-or-comma [prob [back]]`
    if cols[1].contains('-') || cols[1].contains(',') {
        let prob = cols
            .get(2)
            .and_then(|s| s.parse::<f64>().ok())
            .filter(|v| v.is_finite() && *v <= 0.0 && *v >= -15.0)
            .unwrap_or(-0.001);
        if let Some(hit) = try_pair(cols[0], cols[1], prob, 0.0) {
            return Some(hit);
        }
    }
    // Case B: `phrase syl1 syl2 ... sylN`
    let joined_all = cols[1..].join(",");
    if let Some(hit) = try_pair(cols[0], &joined_all, -0.001, 0.0) {
        return Some(hit);
    }
    // Case C: `phrase syl1 syl2 ... sylN score`
    if cols.len() >= 4 && cols.last().and_then(|s| s.parse::<f64>().ok()).is_some() {
        let joined_wo_score = cols[1..cols.len() - 1].join(",");
        if let Some(hit) = try_pair(cols[0], &joined_wo_score, -0.001, 0.0) {
            return Some(hit);
        }
    }
    None
}

/// Transactional user phrase importer supporting:
/// 1. Native `MJSR version 1.0.0` exports (with optional `<database>` SQLite hex payload
///    strictly validated before mutation, rolling back on corruption or schema mismatch — Test 13 / C5).
/// 2. McBopomofo / vChewing `data.txt` (`詞彙 ㄅ-ㄆ-ㄇ` or `詞彙 ㄅ ㄆ ㄇ`) and clean UTF-8 TSV lists.
pub fn phrase_import_file(user_db_path: &Path, file_path: &Path) -> bool {
    let Ok(raw_content) = fs::read_to_string(file_path) else {
        return false;
    };
    if raw_content.contains('\0') {
        return false;
    }
    let content = raw_content.strip_prefix('\u{FEFF}').unwrap_or(&raw_content);
    let mut lines = content.lines();
    let Some(header) = lines.next() else {
        return false;
    };

    let mut rows: Vec<(String, String, f64, f64)> = Vec::new();
    let mut imported_bigrams: Option<Vec<(String, String, String, f64)>> = None;
    let mut imported_overrides: Option<Vec<(String, String)>> = None;

    if header.contains("MJSR version 1.0.0") {
        let mut saw_db_begin = false;
        let mut saw_db_end = false;
        let mut db_hex = String::new();

        for raw_line in lines {
            let line = raw_line.trim();
            if !saw_db_begin {
                if line.is_empty() || line.starts_with('#') {
                    continue;
                }
                if line.contains("<database>") {
                    saw_db_begin = true;
                    continue;
                }
                let cols: Vec<&str> = line.split_whitespace().collect();
                if cols.len() < 4 {
                    continue;
                }
                let phrase = cols[0];
                let reading = cols[1];
                let prob = cols[2].parse::<f64>().unwrap_or(-0.001);
                let back = cols[3].parse::<f64>().unwrap_or(0.0);
                if let Some(qs) =
                    parse_validated_user_reading_qstring(reading, phrase.chars().count(), true)
                {
                    rows.push((qs, phrase.to_string(), prob, back));
                }
            } else {
                if line.contains("</database>") {
                    saw_db_end = true;
                    break;
                }
                db_hex.push_str(line);
            }
        }

        // If <database> section is present, decode and validate BEFORE mutating user_db!
        if saw_db_begin {
            if !saw_db_end {
                return false;
            }
            let Some(raw_bytes) = decode_hex_bytes(&db_hex) else {
                return false;
            };
            if raw_bytes.len() < 16 || &raw_bytes[0..16] != b"SQLite format 3\0" {
                return false;
            }
            let seq = IMPORT_TMP_SEQ.fetch_add(1, Ordering::Relaxed);
            let tmp_path = std::env::temp_dir().join(format!(
                "keykey_import_{}_{}.db",
                std::process::id(),
                seq
            ));
            if fs::write(&tmp_path, &raw_bytes).is_err() {
                return false;
            }
            let parsed_cache =
                (|| -> Result<(Vec<(String, String, String, f64)>, Vec<(String, String)>), String> {
                    let imp = SqliteDb::open_readonly(tmp_path.to_str().ok_or("bad path")?)?;
                    if !imp.has_table("user_bigram_cache")?
                        || !imp.has_table("user_candidate_override_cache")?
                    {
                        return Err("missing cache tables".to_string());
                    }
                    let mut bis = Vec::new();
                    {
                        let mut st = imp.prepare(
                            "SELECT qstring, previous, current, probability FROM user_bigram_cache",
                        )?;
                        while st.step()? == StepResult::Row {
                            bis.push((
                                st.col_text(0),
                                st.col_text(1),
                                st.col_text(2),
                                st.col_f64(3),
                            ));
                        }
                    }
                    let mut ovs = Vec::new();
                    {
                        let mut st = imp
                            .prepare("SELECT qstring, current FROM user_candidate_override_cache")?;
                        while st.step()? == StepResult::Row {
                            ovs.push((st.col_text(0), st.col_text(1)));
                        }
                    }
                    Ok((bis, ovs))
                })();
            let _ = fs::remove_file(&tmp_path);
            match parsed_cache {
                Ok((bis, ovs)) => {
                    imported_bigrams = Some(bis);
                    imported_overrides = Some(ovs);
                }
                Err(_) => return false,
            }
        }
    } else {
        // Universal non-MJSR mode: reject stray <database> payloads without MJSR header.
        if content.contains("<database>") {
            return false;
        }
        for raw_line in content.lines() {
            if let Some(row) = parse_universal_phrase_line(raw_line) {
                rows.push(row);
            }
        }
        if rows.is_empty() {
            return false;
        }
    }

    let Ok(db) = open_or_init_user_phrase_db(user_db_path, 1000) else {
        return false;
    };
    if db.execute("BEGIN IMMEDIATE").is_err() {
        return false;
    }
    let applied = (|| -> Result<(), String> {
        {
            let mut chk = db.prepare(
                "SELECT 1 FROM user_unigrams WHERE qstring = ? AND current = ? LIMIT 1",
            )?;
            let mut ins = db.prepare(
                "INSERT INTO user_unigrams (qstring, current, probability, backoff) VALUES (?, ?, ?, ?)",
            )?;
            let mut unex = db.prepare(
                "DELETE FROM user_phrase_exclusions WHERE qstring = ? AND current = ?",
            )?;
            for (qs, phrase, prob, back) in &rows {
                unex.reset();
                unex.bind_text(1, qs)?;
                unex.bind_text(2, phrase)?;
                unex.step()?;

                chk.reset();
                chk.bind_text(1, qs)?;
                chk.bind_text(2, phrase)?;
                if chk.step()? == StepResult::Row {
                    continue;
                }
                ins.reset();
                ins.bind_text(1, qs)?;
                ins.bind_text(2, phrase)?;
                ins.bind_f64(3, *prob)?;
                ins.bind_f64(4, *back)?;
                ins.step()?;
            }
        }
        if let (Some(bis), Some(ovs)) = (imported_bigrams, imported_overrides) {
            db.execute("DELETE FROM user_bigram_cache")?;
            db.execute("DELETE FROM user_candidate_override_cache")?;
            {
                let mut ins = db.prepare(
                    "INSERT INTO user_bigram_cache (qstring, previous, current, probability) VALUES (?, ?, ?, ?)",
                )?;
                for (q, prev, curr, prob) in bis {
                    ins.reset();
                    ins.bind_text(1, &q)?;
                    ins.bind_text(2, &prev)?;
                    ins.bind_text(3, &curr)?;
                    ins.bind_f64(4, prob)?;
                    ins.step()?;
                }
            }
            {
                let mut ins = db.prepare(
                    "INSERT INTO user_candidate_override_cache (qstring, current) VALUES (?, ?)",
                )?;
                for (q, curr) in ovs {
                    ins.reset();
                    ins.bind_text(1, &q)?;
                    ins.bind_text(2, &curr)?;
                    ins.step()?;
                }
            }
        }
        bump_data_version_in_tx(&db)?;
        Ok(())
    })();

    if applied.is_ok() && db.execute("COMMIT").is_ok() {
        true
    } else {
        let _ = db.execute("ROLLBACK");
        false
    }
}

/// Persistent `UserData.db` helper (stores `canned_messages` cache).
pub fn fetch_or_seed_user_persistence(user_dir: &Path, key: &str, default_value: &str) -> String {
    let db_path: PathBuf = user_dir.join("UserData.db");
    let Some(path_str) = db_path.to_str() else {
        return default_value.to_string();
    };
    let Ok(db) = SqliteDb::open_readwrite_create(path_str) else {
        return default_value.to_string();
    };
    db.busy_timeout(200);
    db.enable_wal_or_fallback();
    let _ = db.execute("CREATE TABLE IF NOT EXISTS data (key TEXT, value TEXT);");
    let _ = db.execute("CREATE INDEX IF NOT EXISTS data_index ON data (key);");

    if let Ok(mut st) = db.prepare("SELECT value FROM data WHERE key = ? LIMIT 1") {
        if st.bind_text(1, key).is_ok() {
            if let Ok(StepResult::Row) = st.step() {
                let existing = st.col_text(0);
                if !existing.is_empty() {
                    return existing;
                }
            }
        }
    }
    if !default_value.is_empty() {
        if let Ok(mut ins) = db.prepare("INSERT INTO data (key, value) VALUES (?, ?)") {
            let _ = ins.bind_text(1, key);
            let _ = ins.bind_text(2, default_value);
            let _ = ins.step();
        }
    }
    default_value.to_string()
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::win_ffi;

    #[test]
    fn test_winsqlite3_version_modern() {
        let num = win_ffi::sqlite_libversion_number();
        assert!(num >= 3_040_000, "expected modern winsqlite3, got {num}");
    }

    #[test]
    fn test_exclusions_and_universal_phrase_importer() {
        let dir = std::env::temp_dir().join(format!("kk_userdb_unit_{}", std::process::id()));
        let _ = fs::remove_dir_all(&dir);
        fs::create_dir_all(&dir).unwrap();
        let db_path = dir.join("SmartMandarinUserData.db");

        // Exclusion CRUD + auto-un-exclude on explicit re-add
        assert_eq!(phrase_get_exclusion_count(&db_path), 0);
        assert!(phrase_add_exclusion(&db_path, "測試詞", "ㄘㄜˋ,ㄕˋ,ㄘˊ"));
        assert_eq!(phrase_get_exclusion_count(&db_path), 1);
        let row = phrase_get_exclusion_row(&db_path, 0).expect("row 0");
        assert_eq!(row.0, "測試詞");
        assert_eq!(row.1, "ㄘㄜˋ,ㄕˋ,ㄘˊ");

        assert!(phrase_add_or_update(&db_path, "測試詞", "ㄘㄜˋ,ㄕˋ,ㄘˊ"));
        assert_eq!(
            phrase_get_exclusion_count(&db_path),
            0,
            "Explicitly re-adding a phrase must un-exclude it"
        );

        assert!(phrase_add_exclusion(&db_path, "測試詞", "ㄘㄜˋ,ㄕˋ,ㄘˊ"));
        assert!(phrase_remove_exclusion(&db_path, "測試詞", "ㄘㄜˋ,ㄕˋ,ㄘˊ"));
        assert_eq!(phrase_get_exclusion_count(&db_path), 0);

        // Universal importer: McBopomofo hyphenated + vChewing space-separated + UTF-8 TSV
        let import_path = dir.join("mcbopomofo_data.txt");
        fs::write(
            &import_path,
            "# format org.openvanilla.mcbopomofo.sorted\n\
             小麥注音 ㄒㄧㄠˇ-ㄇㄞˋ-ㄓㄨˋ-ㄧㄣ\n\
             威注音 ㄨㄟ ㄓㄨˋ ㄧㄣ\n\
             自訂片語\tㄗˋ,ㄉㄧㄥˋ,ㄆㄧㄢˋ,ㄩˇ\n",
        )
        .unwrap();
        assert!(phrase_import_file(&db_path, &import_path));
        assert_eq!(phrase_get_count(&db_path), 4);

        // Garbage file without valid phrases must fail cleanly.
        let bad_path = dir.join("garbage.txt");
        fs::write(&bad_path, "not a valid phrase file\nstill invalid\n").unwrap();
        assert!(!phrase_import_file(&db_path, &bad_path));

        // Cantonese user phrase CRUD + export/import round-trip (Yale + Jyutping `"粵:"`)
        assert!(phrase_add_or_update(&db_path, "唔該晒", "粵:m,goi,saai"));
        assert!(phrase_add_or_update(&db_path, "香港人", "heung,gong,yan"));
        assert_eq!(phrase_get_count(&db_path), 6);
        let export_path = dir.join("export_canto.txt");
        assert!(phrase_export_file(&db_path, &export_path));
        let db2_path = dir.join("SmartMandarinUserData2.db");
        assert!(phrase_import_file(&db2_path, &export_path));
        assert_eq!(phrase_get_count(&db2_path), 6);
        let mut saw_canto = false;
        for idx in 0..phrase_get_count(&db2_path) {
            if let Some((p, r)) = phrase_get_row(&db2_path, idx) {
                if p == "唔該晒" && r == "粵:m,goi,saai" {
                    saw_canto = true;
                }
            }
        }
        assert!(saw_canto, "Exported Cantonese phrase must round-trip via MJSR");
        assert!(phrase_delete_exact(&db2_path, "唔該晒", "粵:m,goi,saai"));
        assert_eq!(phrase_get_count(&db2_path), 5);

        // Cantonese `@CA:` initial-abbreviation inline exclusions (2-letter & 3-letter) must
        // round-trip cleanly through PhraseBridge UI without Bopomofo corruption and restore cleanly.
        let mut canto_cache = load_user_cache(&db2_path, 200).unwrap();
        assert!(forget_or_exclude_smart_candidate(
            &db2_path,
            "@CA:hk",
            "香港",
            true,
            &mut canto_cache
        ));
        assert!(forget_or_exclude_smart_candidate(
            &db2_path,
            "@CA:mgs",
            "唔該晒",
            true,
            &mut canto_cache
        ));
        assert_eq!(phrase_get_exclusion_count(&db2_path), 2);
        let mut ex_rows = Vec::new();
        for idx in 0..phrase_get_exclusion_count(&db2_path) {
            ex_rows.push(phrase_get_exclusion_row(&db2_path, idx).unwrap());
        }
        assert!(ex_rows.contains(&("香港".to_string(), "粵簡:hk".to_string())));
        assert!(ex_rows.contains(&("唔該晒".to_string(), "粵簡:mgs".to_string())));
        assert!(phrase_remove_exclusion(&db2_path, "香港", "粵簡:hk"));
        assert!(phrase_remove_exclusion(&db2_path, "唔該晒", "粵簡:mgs"));
        assert_eq!(phrase_get_exclusion_count(&db2_path), 0);

        let _ = fs::remove_dir_all(&dir);
    }

    #[test]
    fn test_forget_candidate_underscore_key_does_not_wildcard_delete_bigrams() {
        let dir = std::env::temp_dir().join(format!(
            "kk_userdb_underscore_{}",
            std::process::id()
        ));
        let _ = fs::remove_dir_all(&dir);
        fs::create_dir_all(&dir).unwrap();
        let db_path = dir.join("SmartMandarinUserData.db");

        // Seed two bigrams for the same `current` character ("在") where one reading is `_d`
        // (literal '_' byte in 79x79 encoding) and another reading is `ad` (matches `_d` under SQLite LIKE!).
        {
            let db = open_or_init_user_phrase_db(&db_path, 200).unwrap();
            db.execute("BEGIN IMMEDIATE").unwrap();
            let mut ins = db
                .prepare("INSERT INTO user_bigram_cache (qstring, previous, current, probability) VALUES (?, ?, ?, ?)")
                .unwrap();
            ins.bind_text(1, "u0 _d").unwrap();
            ins.bind_text(2, "我").unwrap();
            ins.bind_text(3, "在").unwrap();
            ins.bind_f64(4, -0.5).unwrap();
            ins.step().unwrap();

            ins.reset();
            ins.bind_text(1, "u0 ad").unwrap();
            ins.bind_text(2, "我").unwrap();
            ins.bind_text(3, "在").unwrap();
            ins.bind_f64(4, -0.5).unwrap();
            ins.step().unwrap();
            db.execute("COMMIT").unwrap();
        }

        let mut cache = load_user_cache(&db_path, 200).unwrap();
        assert!(forget_or_exclude_smart_candidate(
            &db_path,
            "_d",
            "在",
            false,
            &mut cache
        ));

        let reloaded = load_user_cache(&db_path, 200).unwrap();
        assert!(
            !reloaded.bigrams.contains_key(&("我".to_string(), "_d".to_string(), "在".to_string())),
            "Exact `_d` bigram must be deleted"
        );
        assert!(
            reloaded.bigrams.contains_key(&("我".to_string(), "ad".to_string(), "在".to_string())),
            "`ad` bigram must survive (literal '_' must never act as SQLite LIKE wildcard)"
        );

        // Passing a directory path forces DB open failure and must return false / DbError (never silent success or duplicate).
        assert!(!forget_or_exclude_smart_candidate(&dir, "_d", "在", false, &mut cache));
        assert!(!remove_generic_candidate_order(&dir, "Generic-cj-cin", "a", "日", &mut cache));
        assert_eq!(
            add_user_unigram_inline(&dir, "@C:hoeng-gong", "香港", &mut cache),
            InlinePhraseSaveResult::DbError
        );
        assert_eq!(
            add_user_unigram_inline(&db_path, "@C:hoeng-gong", "香港", &mut cache),
            InlinePhraseSaveResult::Added
        );
        assert_eq!(
            add_user_unigram_inline(&db_path, "@C:hoeng-gong", "香港", &mut cache),
            InlinePhraseSaveResult::AlreadyExists
        );

        let _ = fs::remove_dir_all(&dir);
    }

    #[test]
    fn test_phrase_get_readings_for_char_klm_only_canto_and_bpmf() {
        use crate::klm::{build_klm_bytes, KlmBuildInput};

        let dir = std::env::temp_dir().join(format!(
            "kk_klm_readings_test_{}",
            std::process::id()
        ));
        let _ = fs::remove_dir_all(&dir);
        fs::create_dir_all(&dir).unwrap();
        let klm_path = dir.join("KeyKeyLexicon.klm");
        let missing_db_path = dir.join("KeyKey.db");

        let hao3_q = BopomofoSyllable::from_composed_string("ㄏㄠˇ").absolute_order_string();
        let bytes = build_klm_bytes(&KlmBuildInput {
            version: "2.1.0-test".to_string(),
            unigrams: BTreeMap::from([
                ("@CR:好".to_string(), vec![("hou2 hou3".to_string(), 0.0, 0.0)]),
                ("@CR:唔".to_string(), vec![("m4".to_string(), 0.0, 0.0)]),
            ]),
            bigrams: Vec::new(),
            bpmf_fwd: BTreeMap::from([(hao3_q.clone(), vec!["好".to_string()])]),
            bpmf_rev: BTreeMap::from([("好".to_string(), vec![hao3_q])]),
            assoc: BTreeMap::new(),
            tc2sc_stage0: BTreeMap::new(),
            tc2sc_stage1: BTreeMap::new(),
            system_cins: Vec::new(),
            canned_messages_xml: String::new(),
        })
        .unwrap();
        fs::write(&klm_path, &bytes).unwrap();

        // Direct .klm path and sibling KeyKey.db path (with KeyKey.db absent) both read .klm cleanly.
        assert_eq!(
            phrase_get_readings_for_char(&klm_path, "@CANTO:好"),
            vec!["粵:hou".to_string()]
        );
        assert_eq!(
            phrase_get_readings_for_char(&missing_db_path, "@CANTO:唔"),
            vec!["粵:m".to_string()]
        );
        assert_eq!(
            phrase_get_readings_for_char(&klm_path, "好"),
            vec!["ㄏㄠˇ".to_string()]
        );
        assert_eq!(
            phrase_get_readings_for_char(&klm_path, "唔"),
            vec!["粵:m".to_string()]
        );

        // `@CANTO_SCHEME:` returns scheme-specific toneless readings and `@CANNED:` preserves literal `|`
        let klm2_path = dir.join("KeyKeyLexicon2.klm");
        let bytes2 = build_klm_bytes(&KlmBuildInput {
            version: "2.1.0-test".to_string(),
            unigrams: BTreeMap::from([
                ("@CR:真".to_string(), vec![("zan1".to_string(), 0.0, 0.0)]),
                ("@CR:係".to_string(), vec![("hai6".to_string(), 0.0, 0.0)]),
            ]),
            bigrams: Vec::new(),
            bpmf_fwd: BTreeMap::new(),
            bpmf_rev: BTreeMap::new(),
            assoc: BTreeMap::new(),
            tc2sc_stage0: BTreeMap::new(),
            tc2sc_stage1: BTreeMap::new(),
            system_cins: Vec::new(),
            canned_messages_xml: r#"<?xml version="1.0" encoding="UTF-8"?>
<plist version="1.0"><dict><key>CannedMessages</key><array>
<dict><key>Name</key><string>分隔線</string><key>IsSymbolButtonList</key><string>true</string>
<key>Messages</key><array><string>|</string><string>｜</string></array></dict>
</array></dict></plist>"#
                .to_string(),
        })
        .unwrap();
        fs::write(&klm2_path, &bytes2).unwrap();

        assert_eq!(
            phrase_get_readings_for_char(&klm2_path, "@CANTO_SCHEME:Yale:真"),
            vec!["jan".to_string()]
        );
        assert_eq!(
            phrase_get_readings_for_char(&klm2_path, "@CANTO_SCHEME:EduHK:真"),
            vec!["dzan".to_string()]
        );
        let canned = phrase_get_readings_for_char(&klm2_path, "@CANNED:zh-HK");
        assert_eq!(canned.len(), 1, "@CANNED must return a single joined element");
        assert!(canned[0].contains("常用標點\x1F1\x1F，"));
        assert!(canned[0].contains("\x1E分隔線\x1F1\x1F|\x1F｜"));

        let _ = fs::remove_dir_all(&dir);
    }
}
