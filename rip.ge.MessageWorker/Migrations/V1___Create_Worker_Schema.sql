CREATE TABLE processed_messages (
    id uuid NOT NULL PRIMARY KEY,
    message_id uuid NOT NULL,
    message_type text NOT NULL,
    processed_at timestamptz NOT NULL,
    CONSTRAINT uq_processed_messages_message_id UNIQUE (message_id)
);

CREATE TABLE registered_users (
    id uuid NOT NULL PRIMARY KEY,
    user_id uuid NOT NULL,
    user_name text NOT NULL,
    email text NOT NULL,
    name text NOT NULL,
    registered_at timestamptz NOT NULL,
    CONSTRAINT uq_registered_users_user_id UNIQUE (user_id)
);

CREATE INDEX ix_processed_messages_message_id ON processed_messages (message_id);
CREATE INDEX ix_registered_users_user_id ON registered_users (user_id);
