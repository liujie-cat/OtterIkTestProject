"""Shared art direction in the 512 by 256 mirrored coat chart.

U runs from nape to tail. V runs from spine to belly. Rows are painted
from the rear forward, so nearer locks overlap the base of later ones.
"""
# root u,v, length, half width, slope, arc (in half widths), ink, raised edge
# The arcs turn over the hip, break down at the shoulder and sweep out under the bib.
LOCKS = [
    (345,  67, 44,  8, -.27,  .25, .10,  1),
    (281,  60, 68, 13,  .27,  .04, .19,  1),
    (244,  48, 71, 12,  .08, -.25, .22,  1),
    (197,  32, 79,  8,  .09, -.54, .13,  1),
    (139,  34, 43,  7, -.16, -.21, .17,  1),
    ( 60,  55, 55, 13,  .14, -.18, .14,  1),
    (316, 117, 41, 10, -.27,  .27, .12,  1),
    (279, 111, 55, 10, -.19, -.14, .17,  1),
    (187, 140, 52, 11,  .11,  .23, .13,  1),
    (123,  94, 64, 14,  .41,  .19, .22,  1),
    ( 89,  70, 70, 16,  .43,  .21, .16,  1),
    ( 70, 120, 39, 10,  .52,  .33, .16,  1),
    (241, 213, 42, 11,  .13, -.19, .11, -1),
    (209, 211, 51, 14, -.21,  .29, .17, -1),
    (163, 213, 65, 15, -.31,  .25, .21, -1),
    (124, 221, 62, 15, -.46,  .34, .21, -1),
    ( 91, 230, 47, 11, -.27,  .29, .12, -1),
    (152, 240, 53, 10, -.06,  .18, .13, -1),
]
