-- Create schema before both API replicas start (same table as KT4).
CREATE TABLE IF NOT EXISTS appointments (
    id SERIAL PRIMARY KEY,
    doctor TEXT NOT NULL,
    appointment_time TEXT NOT NULL
);
