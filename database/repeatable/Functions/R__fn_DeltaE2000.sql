CREATE OR ALTER FUNCTION [dbo].[fn_DeltaE2000]
    (@L1 FLOAT, @a1 FLOAT, @b1 FLOAT, @L2 FLOAT, @a2 FLOAT, @b2 FLOAT)
RETURNS FLOAT
WITH SCHEMABINDING
AS
BEGIN
    DECLARE @p25 FLOAT = POWER(CAST(25 AS FLOAT), 7);
    DECLARE @Cbar FLOAT = (SQRT(@a1 * @a1 + @b1 * @b1) + SQRT(@a2 * @a2 + @b2 * @b2)) / 2;
    DECLARE @G FLOAT = 0.5 * (1 - SQRT(POWER(@Cbar, 7) / (POWER(@Cbar, 7) + @p25)));
    DECLARE @a1p FLOAT = (1 + @G) * @a1, @a2p FLOAT = (1 + @G) * @a2;
    DECLARE @C1p FLOAT = SQRT(@a1p * @a1p + @b1 * @b1), @C2p FLOAT = SQRT(@a2p * @a2p + @b2 * @b2);
    DECLARE @h1p FLOAT = CASE WHEN @a1p = 0 AND @b1 = 0 THEN 0 ELSE DEGREES(ATN2(@b1, @a1p)) END;
    DECLARE @h2p FLOAT = CASE WHEN @a2p = 0 AND @b2 = 0 THEN 0 ELSE DEGREES(ATN2(@b2, @a2p)) END;
    IF @h1p < 0 SET @h1p += 360;
    IF @h2p < 0 SET @h2p += 360;

    DECLARE @dLp FLOAT = @L2 - @L1, @dCp FLOAT = @C2p - @C1p, @dhDeg FLOAT = 0;
    IF @C1p * @C2p <> 0
        SET @dhDeg = CASE WHEN ABS(@h2p - @h1p) <= 180 THEN @h2p - @h1p
                        WHEN @h2p - @h1p > 180 THEN @h2p - @h1p - 360
                        ELSE @h2p - @h1p + 360 END;
    DECLARE @dHp FLOAT = 2 * SQRT(@C1p * @C2p) * SIN(RADIANS(@dhDeg / 2));

    DECLARE @Lbp FLOAT = (@L1 + @L2) / 2, @Cbp FLOAT = (@C1p + @C2p) / 2, @hbp FLOAT;
    SET @hbp = CASE WHEN @C1p * @C2p = 0 THEN @h1p + @h2p
                    WHEN ABS(@h1p - @h2p) <= 180 THEN (@h1p + @h2p) / 2
                    WHEN @h1p + @h2p < 360 THEN (@h1p + @h2p + 360) / 2
                    ELSE (@h1p + @h2p - 360) / 2 END;

    DECLARE @T FLOAT = 1 - 0.17 * COS(RADIANS(@hbp - 30)) + 0.24 * COS(RADIANS(2 * @hbp))
                         + 0.32 * COS(RADIANS(3 * @hbp + 6)) - 0.20 * COS(RADIANS(4 * @hbp - 63));
    DECLARE @dTheta FLOAT = 30 * EXP(-POWER((@hbp - 275) / 25, 2));
    DECLARE @RC FLOAT = 2 * SQRT(POWER(@Cbp, 7) / (POWER(@Cbp, 7) + @p25));
    DECLARE @SL FLOAT = 1 + (0.015 * POWER(@Lbp - 50, 2)) / SQRT(20 + POWER(@Lbp - 50, 2));
    DECLARE @SC FLOAT = 1 + 0.045 * @Cbp;
    DECLARE @SH FLOAT = 1 + 0.015 * @Cbp * @T;
    DECLARE @RT FLOAT = -SIN(RADIANS(2 * @dTheta)) * @RC;

    RETURN SQRT(POWER(@dLp / @SL, 2) + POWER(@dCp / @SC, 2) + POWER(@dHp / @SH, 2)
                + @RT * (@dCp / @SC) * (@dHp / @SH));
END
