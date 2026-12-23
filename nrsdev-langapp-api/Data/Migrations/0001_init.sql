-- First schema for the Postgres database (Neon in production).
-- DbUp runs each script in Data/Migrations once, in name order, and records it
-- in schemaversions. Never edit a script that has run in production: add a
-- new one.

CREATE EXTENSION IF NOT EXISTS vector;

-- One row per person, keyed by the Entra object id (oid), which is the same in
-- every app. The app a row of data belongs to is in the app column of the
-- data tables.
CREATE TABLE users (
    id                uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    entra_oid         text NOT NULL UNIQUE,
    email             text,
    display_name      text,
    identity_provider text,
    is_pro            boolean NOT NULL DEFAULT false,
    pro_expires_at    timestamptz,
    created_at        timestamptz NOT NULL DEFAULT now()
);

-- Every drill result, as the app recorded it. client_event_id makes uploads
-- safe to retry.
CREATE TABLE study_events (
    id              bigserial PRIMARY KEY,
    user_id         uuid NOT NULL REFERENCES users (id) ON DELETE CASCADE,
    client_event_id uuid NOT NULL,
    app             text NOT NULL,
    book            text NOT NULL,
    item_key        text NOT NULL,
    result          char(1) NOT NULL CHECK (result IN ('p', 'h', 'c')),
    occurred_at     timestamptz NOT NULL,
    received_at     timestamptz NOT NULL DEFAULT now(),
    UNIQUE (user_id, client_event_id)
);

CREATE INDEX study_events_user_app_book_time
    ON study_events (user_id, app, book, occurred_at);

-- The progress a phone already had for a book before its first upload.
-- Events recorded after it are replayed on top.
CREATE TABLE study_baselines (
    user_id        uuid NOT NULL REFERENCES users (id) ON DELETE CASCADE,
    app            text NOT NULL,
    book           text NOT NULL,
    item_key       text NOT NULL,
    perfect_count  integer NOT NULL CHECK (perfect_count >= 0),
    recent_results text NOT NULL,
    last_practiced timestamptz,
    PRIMARY KEY (user_id, app, book, item_key)
);

-- Coach answers with their embeddings, searched by similarity for the coach.
CREATE TABLE coach_answers (
    id              bigserial PRIMARY KEY,
    user_id         uuid NOT NULL REFERENCES users (id) ON DELETE CASCADE,
    app             text NOT NULL,
    target_language text NOT NULL,
    question        text NOT NULL,
    correct_answer  text NOT NULL,
    given_answer    text NOT NULL,
    is_correct      boolean NOT NULL,
    embedding       vector(1536) NOT NULL,
    created_at      timestamptz NOT NULL DEFAULT now()
);

CREATE INDEX coach_answers_user_app ON coach_answers (user_id, app);
CREATE INDEX coach_answers_embedding
    ON coach_answers USING hnsw (embedding vector_cosine_ops);

-- LLM calls and tokens per UTC day. subject is a user id, 'anonymous' or
-- 'global' (every call), for the per-user quota and the global budget.
CREATE TABLE llm_usage (
    day     date NOT NULL,
    subject text NOT NULL,
    calls   integer NOT NULL DEFAULT 0,
    tokens  bigint NOT NULL DEFAULT 0,
    PRIMARY KEY (day, subject)
);
