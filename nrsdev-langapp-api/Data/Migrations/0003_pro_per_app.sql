-- Pro is bought per app: Pro in nalelu doesn't unlock HanDrills or Navika.
-- Nobody had bought Pro yet, so the account-wide columns go without copying.
CREATE TABLE user_pro (
    user_id    uuid NOT NULL REFERENCES users (id) ON DELETE CASCADE,
    app        text NOT NULL,
    expires_at timestamptz,
    PRIMARY KEY (user_id, app)
);

ALTER TABLE users DROP COLUMN is_pro, DROP COLUMN pro_expires_at;
