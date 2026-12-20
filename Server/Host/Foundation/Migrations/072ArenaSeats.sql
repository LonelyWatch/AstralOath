CREATE TABLE IF NOT EXISTS arena_room_seat (
    room_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    seat TINYINT UNSIGNED NOT NULL,
    player_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    PRIMARY KEY (room_id, seat),
    UNIQUE KEY arena_seat_player (player_id),
    CONSTRAINT arena_seat_number CHECK (seat IN (1, 2)),
    CONSTRAINT arena_seat_room_fk FOREIGN KEY (room_id) REFERENCES arena_room(id) ON DELETE CASCADE,
    CONSTRAINT arena_seat_member_fk FOREIGN KEY (player_id) REFERENCES arena_room_member(player_id) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Preserve the previous owner/first-opponent lineup for rooms open at migration.
INSERT INTO arena_room_seat (room_id, seat, player_id)
SELECT room_id, position_no, player_id FROM (
    SELECT m.room_id, m.player_id, ROW_NUMBER() OVER (
        PARTITION BY m.room_id ORDER BY (m.player_id = r.host_id) DESC, m.joined_at, m.player_id
    ) AS position_no
    FROM arena_room_member m JOIN arena_room r ON r.id = m.room_id
    WHERE NOT EXISTS (SELECT 1 FROM arena_room_seat s WHERE s.room_id = m.room_id)
) AS ranked_members WHERE position_no <= 2;
